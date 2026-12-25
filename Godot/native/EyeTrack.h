#pragma once
#include "../../source/nal/NalPose.h"

struct EyeTrack {
    static constexpr int Values = 14;

    explicit EyeTrack(const NalSkeletonData& rig) {
        for (const auto& [index, name] : rig.bone_map) {
            if (name == "shake_root") nodes[0] = index;
            if (name == "camera_root") nodes[1] = index;
        }
    }

    void begin(int samples) {
        moved = false;
        if (nodes[0] >= 0 && nodes[1] >= 0) values.assign(size_t(samples) * Values, 0.f);
        else values.clear();
    }

    void sample(const std::vector<std::array<float, 16>>& world, int at) {
        if (values.empty()) return;
        for (int i = 0; i < 2; ++i) {
            if (size_t(nodes[i]) >= world.size()) continue;
            const float* matrix = world[nodes[i]].data();
            float* key = values.data() + at * Values + i * 7;
            GlbMatrixToTRS(matrix, key, key + 3);
            for (int j = 0; j < 3; ++j) moved |= std::fabs(key[j]) > 0.001f || std::fabs(key[3 + j]) > 0.001f;
        }
    }

    const float* keys() const { return moved ? values.data() : nullptr; }

private:
    int nodes[2] = {-1, -1};
    bool moved = false;
    std::vector<float> values;
};
