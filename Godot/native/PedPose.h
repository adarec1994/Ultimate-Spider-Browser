#pragma once

#include "../../source/nal/NalPose.h"

// The compact pedestrian codec (version 0x500) uses fixed-size 48-byte
// frames instead of character components. See USM 0x5F4DA0 (unpack) and
// 0x5F52C0 (pose). Offsets below are relative to the PCSKEL or frame.
struct PedPose {
    static constexpr uint32_t Version = 0x500;
    using Matrix = std::array<float, 16>;
    using Vector = std::array<float, 3>;

    template<class T>
    static T read(const uint8_t* p) {
        T value;
        std::memcpy(&value, p, sizeof(T));
        return value;
    }

    static bool isRig(const uint8_t* bytes, int size) {
        return size >= 720 && read<uint32_t>(bytes + 4) == Version;
    }

    static GlbExportQuat unpackHand(uint32_t bits) {
        auto signedBits = [](uint32_t value, int width) {
            int sign = 1 << (width - 1);
            return (int(value & (2 * sign - 1)) ^ sign) - sign;
        };
        return GlbQuatFromXYZ(signedBits(bits >> 21, 11) / 1023.f,
                              signedBits(bits >> 11, 10) / 511.f,
                              signedBits(bits, 11) / 1023.f);
    }

    static bool evaluate(const uint8_t* frame, const uint8_t* source, const uint8_t* target,
                         std::vector<Matrix>& world) {
        if (world.size() != 21) return false;
        Matrix identity;
        GlbMat4Identity(identity.data());
        auto angle = [](int v, int limit = 255) { return (float(v) / limit - 0.5f) * 1.57079633f; };
        auto offset = [&](int joint) { return read<Vector>(target + 288 + 12 * (joint - 1)); };
        auto joint = [&](int bone, int parent, GlbExportQuat rotation, Vector position) {
            Matrix local;
            GlbMat4FromNalQuat(rotation, local.data());
            std::copy(position.begin(), position.end(), local.begin() + 12);
            if (parent < 0) world[bone] = local;
            else GlbMat4Multiply(world[parent].data(), local.data(), world[bone].data());
        };
        auto xyz = [&](int at, float scale) -> Vector {
            return {read<int16_t>(frame + at) * scale, read<int16_t>(frame + at + 2) * scale,
                    read<int16_t>(frame + at + 4) * scale};
        };

        auto r = xyz(0, 1.f / 32767);
        auto root = GlbQuatMul(GlbQuatFromXYZ(r[0], r[1], r[2]), {0, 0.70710678f, -0.70710678f, 0});
        joint(0, -1, root, xyz(16, 0.001f));
        for (int i = 0; i < 4; ++i) {
            int packed = frame[6 + (i & 1)];
            float x = i < 2 ? angle(frame[8 + 2*i]) : angle(packed >> 4, 15);
            float y = i < 2 ? angle(frame[9 + 2*i]) : angle(packed & 15, 15);
            joint(i+1, i, GlbQuatMul(GlbQuatAxisAngle(0, x), GlbQuatAxisAngle(1, y)), offset(i+1));
        }

        // The shared clips store targets in the source actor's proportions.
        // Rescale each reach to the actual pedestrian before solving the limb.
        auto limb = [&](int at, float& ratio) {
            auto from = read<NalIKData>(source + at);
            auto to = read<NalIKData>(target + at);
            ratio = (to.fUpperArmLength + to.fLowerArmLength) /
                    (from.fUpperArmLength + from.fLowerArmLength);
            return to;
        };
        for (int side = 0; side < 2; ++side) {
            int arm = 5 + side*4, leg = 13 + side*4;
            GlbExportQuat shoulder = side
                ? GlbExportQuat{-0.057266f, 0.736924f, 0.673209f, 0.021265f}
                : GlbExportQuat{ 0.057266f, 0.736924f,-0.673209f, 0.021265f};
            auto swing = GlbQuatFromYZAngles(angle(frame[12+side*2]), angle(frame[13+side*2]));
            joint(arm, 2, GlbQuatMul(swing, shoulder), offset(arm));

            float scale;
            auto armIK = limb(624 + side*24, scale);
            auto hand = unpackHand(read<uint32_t>(frame + 24 + side*4));
            joint(arm+3, arm, hand, xyz(32 + side*6, 0.001f * scale));
            GlbSolveNalIk(world[arm].data(), offset(arm+1), world[arm+3].data(), armIK,
                          0, true, side == 1, world[arm+1].data(), world[arm+2].data());

            auto legIK = limb(672 + side*24, scale);
            Matrix foot, thigh, calf;
            GlbMat4FromNalQuat({0,0,0,1}, foot.data());
            foot[12] = read<int8_t>(frame + 44 + side*2) * (2.f / 127) * scale;
            foot[13] = side ? -0.1f : 0.1f;
            foot[14] = read<int8_t>(frame + 45 + side*2) * (2.f / 127) * scale;
            GlbSolveNalIk(identity.data(), offset(leg), foot.data(), legIK, 0, false, false,
                          thigh.data(), calf.data());
            GlbMat4Multiply(world[0].data(), thigh.data(), world[leg].data());
            GlbMat4Multiply(world[0].data(), calf.data(), world[leg+1].data());
            float ankle = angle(side ? frame[22] & 15 : frame[22] >> 4, 15);
            joint(leg+2, leg+1, GlbQuatAxisAngle(1, ankle), offset(leg+2));
            joint(leg+3, leg+2, {0.70710678f,0,0.70710678f,0}, offset(leg+3));
        }
        return true;
    }
};
