#pragma once
#include "../../source/nal/NalPose.h"

struct RootTrack {
    static constexpr int Values = 7;

    static bool read(const std::vector<uint8_t>& data, const NalAnimEntry& clip, int samples, std::vector<float>& keys) {
        for (const auto& component : clip.components) {
            if (component.comp_ix != NalComp::FAKEROOT_STD || component.per_anim_data_offset < 0) continue;
            const size_t at = component.per_anim_data_offset;
            if (at + 40 > data.size()) return false;
            float total[Values];
            uint32_t mask, codecs;
            std::memcpy(total, data.data() + at, sizeof total);
            std::memcpy(&mask, data.data() + at + 28, 4);
            std::memcpy(&codecs, data.data() + at + 36, 4);
            if (mask > 7 || !(mask & 1) || codecs > data.size() - at - Values) return false;

            const int tracks = mask & 2 ? Values : Values - 1;
            const uint8_t* codec = data.data() + at + codecs;
            NalTrackState state[Values];
            NalBitStream bits(component.encoded_data.data(), component.encoded_data.size());
            keys.assign(size_t(samples) * Values, 0.f);
            for (int frame = 0; frame < samples; ++frame) {
                float* key = keys.data() + frame * Values;
                if (frame == clip.frame_count) {
                    const float sign = total[3] < 0 ? -1.f : 1.f;
                    for (int i = 0; i < 3; ++i) { key[i] = total[i] * sign; key[3 + i] = total[4 + i]; }
                    key[6] = keys[6];
                    break;
                }
                nal_dequant_tracks(state, codec, tracks, bits, frame, DEQUANT_SCALE * clip.current_time, clip.is_scene_anim());
                if (frame) {
                    if (frame == 1) nal_reconstruct_quat_initial(state, 0);
                    else nal_apply_quat_delta_accum(state, 0);
                    integrate_scalar_tracks(state, 3, tracks - 3, frame);
                }
                for (int i = 0; i < tracks; ++i) {
                    if (!std::isfinite(state[i].whole)) return false;
                    key[i] = state[i].whole;
                }
            }
            return true;
        }
        return false;
    }
};
