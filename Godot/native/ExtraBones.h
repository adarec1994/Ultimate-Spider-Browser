#pragma once
#include "../../source/nal/NalPose.h"

struct ExtraBones {
    template <class Clip>
    static void remap(Clip& clip, const NalSkeletonData& from, const NalSkeletonData& to) {
        if (&from == &to) return;
        for (auto& track : clip.components) {
            if (track.comp_ix != NalComp::ARBITRARY_PO) continue;
            const auto *a = part(from), *b = part(to);
            if (a && b && !same(*a, *b)) remap(track, *a, *b);
        }
    }

private:
    struct Channel {
        bool used = false;
        int at = -1;
        std::array<float, 3> still{};
    };

    static const NalComponentData* part(const NalSkeletonData& rig) {
        for (const auto& c : rig.components)
            if (c.type_id == NalCompType::ArbitraryPO) return &c;
        return nullptr;
    }

    static bool same(const NalComponentData& a, const NalComponentData& b) {
        if (a.arb_nodes.size() != b.arb_nodes.size() || a.default_pose.quat_count != b.default_pose.quat_count ||
            a.default_pose.position_count != b.default_pose.position_count) return false;
        for (size_t i = 0; i < a.arb_nodes.size(); ++i) {
            const auto &m = a.arb_nodes[i], &n = b.arb_nodes[i];
            if (m.name != n.name || m.quat_ix != n.quat_ix || m.pos_ix != n.pos_ix || m.is_quat_anim != n.is_quat_anim || m.is_pos_anim != n.is_pos_anim) return false;
        }
        return true;
    }

    template <class Track>
    static void remap(Track& track, const NalComponentData& a, const NalComponentData& b) {
        const int turnsA = std::max(0, a.default_pose.quat_count), turnsB = std::max(0, b.default_pose.quat_count);
        std::vector<Channel> plan(turnsB + std::max(0, b.default_pose.position_count));
        auto moves = [&](int channel) {
            Channel c;
            if (!track.channel_enabled(channel)) return c;
            c.used = true;
            c.at = 0;
            for (int i = 0; i < channel; ++i) c.at += track.channel_enabled(i) ? 3 : 0;
            return c;
        };
        for (const auto& mine : b.arb_nodes) {
            const auto found = std::find_if(a.arb_nodes.begin(), a.arb_nodes.end(), [&](const auto& n) { return n.name_hash == mine.name_hash && n.name == mine.name; });
            if (found == a.arb_nodes.end()) continue;
            if (mine.is_quat_anim && mine.quat_ix < turnsB) {
                auto& c = plan[mine.quat_ix];
                if (found->is_quat_anim) c = moves(found->quat_ix);
                else if (found->quat_ix < a.arb_skel_quats.size()) {
                    const auto& q = a.arb_skel_quats[found->quat_ix];
                    const float sign = q.w < 0.f ? -1.f : 1.f;
                    c = {true, -1, {sign * q.x, sign * q.y, sign * q.z}};
                }
            }
            if (mine.is_pos_anim && size_t(turnsB) + mine.pos_ix < plan.size()) {
                auto& c = plan[turnsB + mine.pos_ix];
                if (found->is_pos_anim) c = moves(turnsA + found->pos_ix);
                else if (found->pos_ix < a.arb_skel_positions.size()) c = {true, -1, a.arb_skel_positions[found->pos_ix]};
            }
        }
        for (auto& frame : track.decoded.frames) {
            std::vector<float> values;
            for (const auto& c : plan) {
                if (!c.used) continue;
                for (int j = 0; j < 3; ++j) values.push_back(c.at < 0 ? c.still[j] : size_t(c.at + j) < frame.size() ? frame[c.at + j] : 0.f);
            }
            frame = std::move(values);
        }
        track.mask_words.assign(std::max<size_t>(1, (plan.size() + 31) / 32), 0u);
        track.arbitrary_active_quat_count = track.ntracks = 0;
        for (size_t i = 0; i < plan.size(); ++i) {
            if (!plan[i].used) continue;
            track.mask_words[i / 32] |= 1u << (i % 32);
            track.ntracks += 3;
            if (int(i) < turnsB) ++track.arbitrary_active_quat_count;
        }
        track.mask = track.mask_words[0];
    }
};
