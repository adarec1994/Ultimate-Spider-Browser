#pragma once
#include "../../source/nal/NalPose.h"

// Layout used by the procedural pass in source/render/Render.cpp.
// Each chain exports diameter/activity/pull and six skeleton-space points.
// Point numbering is significant: Venom stores them in reverse matrix order.
struct TentacleTracks {
    static constexpr int chains = 5, points = 6, vectors = points + 1;
    int mask = 0;
    int indices[chains][points]{};
    std::array<float, chains * 3> defaults{};

    explicit TentacleTracks(const NalSkeletonData& rig, int bones) {
        static const std::string prefixes[chains] = {
            "uplefttent_", "uprighttent_", "lowlefttent_", "lowrighttent_", "tongue_"};
        int found[chains]{};
        bool hasComponent = false;
        for (const auto& component : rig.components) {
            if (component.type_id == NalCompType::Tentacles) {
                hasComponent = true;
                const auto& values = component.default_pose.tentacle_values;
                std::copy_n(values.begin(), std::min(values.size(), defaults.size()), defaults.begin());
            }
            for (const auto& node : component.arb_nodes) {
                if (node.my_matrix_ix < 0 || node.my_matrix_ix >= bones) continue;
                const auto name = StrToLower(node.name);
                for (int c = 0; c < chains; ++c) {
                    if (name.size() != prefixes[c].size() + 1 || name.rfind(prefixes[c], 0) != 0) continue;
                    int point = name.back() - '1';
                    if (point < 0 || point >= points) continue;
                    indices[c][point] = node.my_matrix_ix;
                    found[c] |= 1 << point;
                }
            }
        }
        if (hasComponent)
            for (int c = 0; c < chains; ++c)
                if (found[c] == (1 << points) - 1) mask |= 1 << c;
    }

    // The buffer is track-major, as are the bone keys in NalBridge. Clips
    // without this component retain zero widths and retract the previous pose.
    void sample(const NalAnimEntry& clip, int frame,
                const std::vector<std::array<float,16>>& world, float* out, int samples) const {
        const NalAnimComponent* control = nullptr;
        bool positions = false;
        for (const auto& component : clip.components) {
            if (frame >= static_cast<int>(component.decoded.frames.size())) continue;
            if (component.comp_ix == NalComp::TENTACLE) control = &component;
            if (component.comp_ix == NalComp::ARBITRARY_PO) positions = true;
        }
        if (!positions || !control) return;

        auto pose = defaults;
        const auto& values = control->decoded.frames[frame];
        size_t cursor = 0;
        for (int i = 0; i < chains*3 && cursor < values.size(); ++i)
            if (control->channel_enabled(i)) pose[i] = values[cursor++];

        for (int c = 0; c < chains; ++c) {
            if (!(mask & (1 << c))) continue;
            float* profile = out + c * vectors * samples * 3;
            for (int j = 0; j < 3; ++j)
                profile[j] = std::isfinite(pose[c*3+j]) ? pose[c*3+j] : 0;
            profile[0] = std::clamp(profile[0], 0.f, 4.f);
            for (int p = 0; p < points; ++p) {
                const float* xyz = world[indices[c][p]].data() + 12;
                auto* key = profile + (p + 1) * samples * 3;
                for (int j = 0; j < 3; ++j) {
                    if (std::isfinite(xyz[j])) key[j] = xyz[j];
                    else profile[0] = 0;
                }
            }
        }
    }
};
