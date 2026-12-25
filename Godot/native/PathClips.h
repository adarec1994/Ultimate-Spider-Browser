#pragma once
#include "../../source/nal/NalAnimation.h"
#include <array>
#include <cstring>
#include <vector>

namespace PathClips {

inline bool isRig(const NalSkeletonData& rig) {
    return rig.generic_matrix_commands.empty() && rig.generic_component_slot_count > 0 && !rig.generic_component_infos.empty() &&
           !rig.generic_component_scales.empty() && rig.generic_component_infos[0].type_name.find("traj") != std::string::npos;
}

inline bool read(const std::vector<uint8_t>& blob, size_t at, int frames, const NalSkeletonData& rig, std::vector<float>& keys) {
    using namespace NalGenericCodecDetail;
    auto u32 = [&](size_t offset) { uint32_t v = 0; if (offset + 4 <= blob.size()) std::memcpy(&v, blob.data() + offset, 4); return v; };
    if (frames < 1 || frames > 65536 || at + 0x84 > blob.size()) return false;
    const uint32_t headerSize = u32(at + 0x54), headerAlign = u32(at + 0x58), chunks = u32(at + 0x64), perChunk = u32(at + 0x68), frameAlign = u32(at + 0x74);
    if (!chunks || !perChunk) return false;
    const size_t words = (rig.generic_component_slot_count + 31u) / 32u, maskAt = (at + 0x83u) & ~size_t(3);
    const size_t header = align_up(maskAt + words * 4, headerAlign);
    if (header + headerSize > blob.size() || headerSize < 4 || !(u32(maskAt) & 1u)) return false;
    float shared = 1.f;
    std::memcpy(&shared, blob.data() + header, 4);
    const float scale = rig.generic_component_scales[0] * shared;
    const size_t table = align_up(header + headerSize, 4), data = table + size_t(chunks) * 4;
    if (data > blob.size()) return false;
    keys.assign(size_t(frames) * 7, 0.f);
    int done = 0;
    for (uint32_t chunk = 0; chunk < chunks && done < frames; ++chunk) {
        size_t cursor = align_up(data, frameAlign) + u32(table + chunk * 4);
        const int count = std::min<int>(perChunk, frames - done);
        auto take = [&](const uint8_t*& bytes, size_t& size) {
            if (cursor >= blob.size()) return false;
            size = blob[cursor++];
            if (cursor + size > blob.size()) return false;
            bytes = blob.data() + cursor;
            cursor += size;
            return true;
        };
        const uint8_t* bytes = nullptr;
        size_t size = 0;
        for (int axis = 0; axis < 3; ++axis) {
            if (!take(bytes, size)) return false;
            const auto places = decode_scalar(bytes, size, count, scale);
            for (int f = 0; f < count; ++f) keys[size_t(done + f) * 7 + axis] = places[f];
        }
        if (!take(bytes, size)) return false;
        const auto turns = decode_quaternion(bytes, size, count, scale);
        for (int f = 0; f < count; ++f) std::memcpy(&keys[size_t(done + f) * 7 + 3], turns[f].data(), 16);
        done += count;
    }
    return done == frames;
}

inline bool readBody(const std::vector<uint8_t>& blob, size_t at, int frames, int samples, const NalSkeletonData& rig, std::vector<float>& keys) {
    using namespace NalGenericCodecDetail;
    auto u32 = [&](size_t offset) { uint32_t v = 0; if (offset + 4 <= blob.size()) std::memcpy(&v, blob.data() + offset, 4); return v; };
    if (frames < 1 || frames > 65536 || at + 0x84 > blob.size()) return false;
    const uint32_t headerSize = u32(at + 0x54), headerAlign = u32(at + 0x58), chunks = u32(at + 0x64), perChunk = u32(at + 0x68), frameAlign = u32(at + 0x74);
    const size_t words = (rig.generic_component_slot_count + 31u) / 32u, maskAt = (at + 0x83u) & ~size_t(3);
    const size_t header = align_up(maskAt + words * 4, headerAlign), table = align_up(header + headerSize, 4), data = table + size_t(chunks) * 4;
    if (!chunks || !perChunk || data > blob.size()) return false;
    std::vector<uint32_t> mask(words);
    std::memcpy(mask.data(), blob.data() + maskAt, words * 4);

    int before = 0;
    size_t cursor = header;
    const NalSkeletonData::GenericComponentInfo *path = nullptr, *floor = nullptr;
    float shared = 1.f, lift = 1.f, total[7] = {};
    for (const auto& info : rig.generic_component_infos) {
        const std::string type = lower(info.type_name);
        if (type.find("usmevent") != std::string::npos || type.find("usmmorph") != std::string::npos) break;
        cursor = align_up(cursor, 4);
        float& scales = path ? lift : shared;
        std::memcpy(&scales, blob.data() + cursor, 4);
        cursor += 4;
        if (path) {
            if (type.find("float1") != std::string::npos) floor = &info;
            break;
        }
        if (type.find("traj") != std::string::npos) {
            path = &info;
            if (!enabled(mask, info.first_component)) continue;
            std::memcpy(total, blob.data() + cursor, 28);
            cursor += 28;
            continue;
        }
        const int streams = type.find("positionorient") != std::string::npos ? 4 : type.find("float3") != std::string::npos ? 3 : 1;
        for (uint32_t i = 0; i < info.component_count; ++i) before += enabled(mask, info.first_component + i) ? streams : 0;
    }
    if (!path || !enabled(mask, path->first_component) || path->first_component >= rig.generic_component_scales.size()) return false;
    const float scale = rig.generic_component_scales[path->first_component] * shared;
    keys.assign(size_t(samples) * 7, 0.f);
    const bool lifted = floor && enabled(mask, floor->first_component) && floor->first_component < rig.generic_component_scales.size();
    if (lifted) lift *= rig.generic_component_scales[floor->first_component];
    else if (floor && size_t(floor->pose_offset) + 4 <= rig.generic_default_pose.size())
        for (int f = 0; f < frames; ++f) std::memcpy(&keys[size_t(f) * 7 + 6], rig.generic_default_pose.data() + floor->pose_offset, 4);
    int done = 0;
    for (uint32_t chunk = 0; chunk < chunks && done < frames; ++chunk) {
        size_t from = align_up(data, frameAlign) + u32(table + chunk * 4);
        for (int i = 0; i < before && from < blob.size(); ++i) from += 1 + size_t(blob[from]);
        const int count = std::min<int>(perChunk, frames - done);
        for (int stream = 0; stream < (lifted ? 5 : 4); ++stream) {
            if (from >= blob.size() || from + 1 + blob[from] > blob.size()) return false;
            const uint8_t* bytes = blob.data() + from + 1;
            const size_t size = blob[from];
            from += 1 + size;
            if (stream == 4) {
                const auto heights = decode_scalar(bytes, size, count, lift);
                for (int f = 0; f < count; ++f) keys[size_t(done + f) * 7 + 6] = heights[f];
            } else if (stream < 3) {
                const auto places = decode_scalar(bytes, size, count, scale);
                for (int f = 0; f < count; ++f) keys[size_t(done + f) * 7 + 3 + stream] = places[f];
            } else {
                const auto turns = decode_quaternion(bytes, size, count, scale);
                for (int f = 0; f < count; ++f)
                    for (int i = 0; i < 3; ++i) keys[size_t(done + f) * 7 + i] = turns[f][3] < 0 ? -turns[f][i] : turns[f][i];
            }
        }
        done += count;
    }
    for (int f = frames; f < samples; ++f) {
        float* key = &keys[size_t(f) * 7];
        for (int i = 0; i < 3; ++i) { key[i] = total[3] < 0 ? -total[i] : total[i]; key[3 + i] = total[4 + i]; }
        key[6] = keys[6];
    }
    return done == frames;
}

}
