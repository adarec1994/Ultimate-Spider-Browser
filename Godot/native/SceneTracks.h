#pragma once
#include "../../source/nal/NalAnimation.h"
#include <array>
#include <cstring>
#include <string>
#include <vector>

namespace SceneTracks {

inline bool readEye(const uint8_t* track, size_t size, std::vector<float>& keys) {
    if (size < 96) return false;
    uint16_t what = 0, frames = 0;
    float step = 0.f;
    uint32_t from = 0;
    std::memcpy(&what, track + 64, 2);
    std::memcpy(&frames, track + 66, 2);
    std::memcpy(&step, track + 68, 4);
    std::memcpy(&from, track + 72, 4);
    const int moves = (what & 1) ? 6 : 0, count = moves + ((what & 2) ? 1 : 0) + ((what & 4) ? 1 : 0);
    if (!frames || 80 + size_t(from) >= size || 80 + count > int(size)) return false;
    NalBitStream bits(track + 80 + from, size - 80 - from);
    NalTrackState state[8];
    step *= DEQUANT_SCALE;
    keys.assign(size_t(frames) * 9, 0.f);
    for (int f = 0; f < frames; ++f) {
        nal_dequant_tracks(state, track + 80, count, bits, f, step, true);
        if (f > 0) {
            if (moves) f == 1 ? nal_reconstruct_quat_initial(state, 0) : nal_apply_quat_delta_accum(state, 0);
            for (int i = moves ? 3 : 0; i < count; ++i) {
                if (f > 1) state[i].delta += state[i].sec_delta;
                state[i].whole += state[i].delta;
            }
        }
        float* key = &keys[size_t(f) * 9];
        if (moves) {
            nal_quat_compose_xyz(state[0].whole, state[1].whole, state[2].whole, key);
            for (int i = 0; i < 3; ++i) key[4 + i] = state[3 + i].whole;
        } else key[3] = 1.f;
        int at = moves;
        if (what & 2) key[7] = state[at++].whole;
        if (what & 4) key[8] = state[at].whole;
    }
    return true;
}

inline bool readPoses(const uint8_t* blob, size_t size, const NalSkeletonData& rig, int& frames, std::vector<uint8_t>& poses, std::vector<uint8_t>& records) {
    using namespace NalGenericCodecDetail;
    auto u32 = [&](size_t at) { uint32_t v = 0; if (at + 4 <= size) std::memcpy(&v, blob + at, 4); return v; };
    frames = int(u32(0x44));
    const uint32_t headerSize = u32(0x54), headerAlign = u32(0x58), chunks = u32(0x64), perChunk = u32(0x68), frameAlign = u32(0x74);
    if (frames < 1 || frames > 65536 || !chunks || !perChunk) return false;
    const size_t words = (rig.generic_component_slot_count + 31u) / 32u, whole = rig.generic_default_pose.size();
    std::vector<uint32_t> mask(words);
    if (128 + words * 4 > size) return false;
    std::memcpy(mask.data(), blob + 128, words * 4);
    const size_t header = align_up(128 + words * 4, headerAlign), table = align_up(header + headerSize, 4), data = table + size_t(chunks) * 4;
    if (data > size) return false;

    struct Part { const NalSkeletonData::GenericComponentInfo* info; std::string type; float scale; bool both; size_t step; };
    std::vector<Part> parts;
    size_t cursor = header, steps = 0;
    for (const auto& info : rig.generic_component_infos) {
        Part part{&info, lower(info.type_name), 1.f, false, steps};
        part.both = part.type.find("orient") != std::string::npos || part.type.find("trajectory") != std::string::npos;
        const bool plain = part.type.find("usm") != std::string::npos || part.type.find("rle") != std::string::npos;
        if (!plain) {
            cursor = align_up(cursor, 4);
            if (cursor + 4 > size) return false;
            std::memcpy(&part.scale, blob + cursor, 4);
            cursor += 4;
            steps += size_t(info.component_count) * (part.both ? 2 : 1);
        }
        for (uint32_t i = 0; i < info.component_count; ++i) {
            if (!enabled(mask, info.first_component + i)) continue;
            if (part.type.find("trajectory") != std::string::npos) cursor += 28;
            else if (part.type.find("usmevent") != std::string::npos && header + headerSize <= size)
                records.assign(blob + std::min(align_up(cursor, 2), header + headerSize), blob + header + headerSize);
        }
        parts.push_back(std::move(part));
    }

    poses.resize(size_t(frames) * whole);
    for (int f = 0; f < frames; ++f) std::memcpy(&poses[size_t(f) * whole], rig.generic_default_pose.data(), whole);
    int done = 0;
    for (uint32_t chunk = 0; chunk < chunks && done < frames; ++chunk) {
        size_t at = align_up(data, frameAlign) + u32(table + chunk * 4);
        const int count = std::min<int>(perChunk, frames - done);
        auto put = [&](int frame, size_t offset, const void* value, size_t bytes) {
            if (offset + bytes <= whole) std::memcpy(&poses[size_t(done + frame) * whole + offset], value, bytes);
        };
        auto lane = [&](size_t offset, float scale) {
            if (at >= size || at + 1 + blob[at] > size) return false;
            const auto values = decode_scalar(blob + at + 1, blob[at], count, scale);
            at += 1 + size_t(blob[at]);
            for (int f = 0; f < count; ++f) put(f, offset, &values[f], 4);
            return true;
        };
        for (const auto& part : parts)
            for (uint32_t i = 0; i < part.info->component_count; ++i) {
                const uint32_t slot = part.info->first_component + i;
                if (!enabled(mask, slot)) continue;
                const bool both = part.both;
                const size_t step = part.step + i * (both ? 2 : 1);
                const float scale = step < rig.generic_component_scales.size() ? rig.generic_component_scales[step] * part.scale : part.scale;
                const bool turn = part.type.find("quatern") != std::string::npos, three = part.type.find("float3") != std::string::npos;
                const bool face = part.type.find("usmmorph") != std::string::npos;
                const bool runs = part.type.find("usmevent") != std::string::npos || part.type.find("rle") != std::string::npos;
                const size_t offset = part.info->pose_offset + size_t(i) * (both ? 28 : turn ? 16 : three || face ? 12 : 4);
                if (face || runs) {
                    at = align_up(at, 4);
                    size_t end = at + size_t(count) * 12;
                    if (runs) { end = at + 4 + u32(at); at += 4; }
                    if (end > size) return false;
                    if (face) for (int f = 0; f < count; ++f) put(f, offset, blob + at + 12 * size_t(f), 12);
                    else for (int f = 0; f < count && at + 2 <= end; at += 2)
                        for (int n = blob[at]; n > 0 && f < count; --n, ++f) put(f, offset, blob + at + 1, 1);
                    at = end;
                    continue;
                }
                if (both || three) for (int axis = 0; axis < 3; ++axis) if (!lane(offset + (both ? 16 : 0) + 4 * axis, scale)) return false;
                if (both || turn) {
                    if (at >= size || at + 1 + blob[at] > size) return false;
                    const auto turns = decode_quaternion(blob + at + 1, blob[at], count, scale);
                    at += 1 + size_t(blob[at]);
                    for (int f = 0; f < count; ++f) put(f, offset, turns[f].data(), 16);
                } else if (!three && !lane(offset, scale)) return false;
            }
        done += count;
    }
    return done == frames;
}

constexpr int PanelKinds = 12;
constexpr int PanelAt[PanelKinds + 1] = {0, 12, 21, 26, 33, 40, 47, 54, 59, 64, 68, 76, 84};

struct Panel {
    int frames = 0, first = 0, last = 0, parts = 0, flags[PanelKinds] = {}, order[PanelKinds] = {}, count = 0;
    std::string names[PanelKinds];
    std::vector<uint32_t> poses;
};

inline bool readPanel(const uint8_t* clip, size_t size, Panel& panel) {
    using namespace NalGenericCodecDetail;
    constexpr float Step = 1.f / 256.f;
    auto u32 = [&](size_t at) { uint32_t v = 0; if (at + 4 <= size) std::memcpy(&v, clip + at, 4); return v; };
    panel.frames = int(u32(84));
    if (size < 160 || panel.frames < 1 || panel.frames > 65536) return false;
    const size_t still = u32(68), moving = u32(72);
    panel.poses.assign(size_t(panel.frames) * PanelAt[PanelKinds], 0u);
    auto put = [&](int frame, int word, const void* value) { std::memcpy(&panel.poses[size_t(frame) * PanelAt[PanelKinds] + word], value, 4); };
    int stills = 0, moves = 0, used[PanelKinds] = {};
    for (int kind = 0; kind < PanelKinds; ++kind) {
        const uint32_t has = u32(96 + 4 * kind);
        if (!(has & 1)) continue;
        panel.parts |= 1 << kind;
        used[panel.count++] = kind;
        if (has & 2) {
            const size_t at = still + u32(still + 4 + 4 * stills++);
            if (kind == 0) { panel.first = int(u32(at)); panel.last = int(u32(at + 4)); }
            else if (kind == 1) panel.flags[kind] = int(u32(at));
            else {
                const bool art = kind == 3 || kind == 4;
                const size_t count = u32(kind == 9 ? at + 4 : at);
                panel.flags[kind] = art ? 0 : int(u32(kind == 9 ? at : at + 4) & 255);
                size_t from = art ? at + 4 : at + 8;
                for (size_t i = 0; i < count && i < 4 && from < size; ++i) {
                    const size_t length = strnlen(reinterpret_cast<const char*>(clip + from), size - from);
                    if (i) panel.names[kind] += '\n';
                    panel.names[kind].append(reinterpret_cast<const char*>(clip + from), length);
                    from += length + 1;
                }
            }
        }
        const size_t tracks = moving + u32(moving + 4 + 4 * moves++);
        const int word = PanelAt[kind];
        int track = 0;
        auto next = [&] { return tracks + u32(tracks + 4 + 4 * size_t(track++)); };
        auto lanes = [&](int to, int count) {
            const size_t at = next();
            for (int lane = 0; lane < count; ++lane) {
                const size_t from = lane == 0 ? at + 4 * size_t(count - 1) : at + u32(at + 4 * size_t(lane - 1));
                if (from >= size) return;
                const auto values = decode_scalar(clip + from, size - from, panel.frames, Step);
                for (int f = 0; f < panel.frames; ++f) put(f, to + lane, &values[f]);
            }
        };
        auto runs = [&](int to) {
            size_t at = next();
            for (int f = 0; f < panel.frames && at + 5 <= size; at += 5)
                for (int n = clip[at] ? clip[at] : 256; n > 0 && f < panel.frames; --n) put(f++, to, clip + at + 1);
        };
        switch (kind) {
        case 0: {
            const size_t at = next();
            if (at >= size) return false;
            const auto turns = decode_quaternion(clip + at, size - at, panel.frames, Step);
            for (int f = 0; f < panel.frames; ++f) for (int i = 0; i < 4; ++i) put(f, word + i, &turns[f][i]);
            lanes(word + 4, 3); lanes(word + 7, 2); lanes(word + 9, 1); runs(word + 10);
            break;
        }
        case 1: lanes(word, 4); lanes(word + 4, 4); runs(word + 8); break;
        case 2: case 7: case 8: lanes(word, 4); runs(word + 4); break;
        case 3: case 4: case 5: case 6: lanes(word, 4); runs(word + 4); lanes(word + 5, 1); runs(word + 6); break;
        case 9: runs(word); lanes(word + 1, 1); lanes(word + 2, 1); runs(word + 3); break;
        default: lanes(word, 3); lanes(word + 3, 3); lanes(word + 6, 1); runs(word + 7); break;
        }
    }
    const size_t order = still + u32(still + 4 * size_t(u32(still)));
    for (int i = 0; i < panel.count; ++i) {
        const uint32_t which = u32(order + 4 * size_t(i));
        panel.order[i] = used[which < uint32_t(panel.count) ? which : i];
    }
    return (panel.parts & 1) != 0;
}

}
