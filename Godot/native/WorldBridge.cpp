#include <map>
#include <array>
#include "../../source/core/Helpers.h"
#define USM_WORLD_READERS_ONLY
#include "../../source/world/WorldCommon.cpp"
#include "../../source/world/SceneEntities.cpp"
#include "../../source/world/Conglomerates.cpp"
#include "../../source/world/Lego.cpp"

struct Binding { uint32_t pack, pcm, name, offset; };
struct EntityFile { uint32_t pack, hash, offset, size; };
using Placement = int (*)(int, uint32_t, uint32_t, int, const float*, const float*, int, int, int, int);

static std::vector<uint8_t> PlacedFile(const std::vector<uint8_t>& block, const SceneEntityMashRecord& rec,
    uint32_t pack, const EntityFile* files, int count, const uint8_t* data, std::array<float, 16>& pose) {
    const size_t object = rec.mashStart + (rec.mashStart == rec.sharedMashStart ? 16 : 0);
    const size_t key = rec.sharedMashStart + ReadU32LE(block, rec.sharedMashStart + 8) + 16;
    if (GetSceneEntityClassId(block, rec) != 6 || object + 272 > block.size() ||
        key + 8 > rec.sharedMashStart + rec.sharedMashSize || ReadU32LE(block, key + 4) != 4) return {};
    memcpy(pose.data(), block.data() + object + 208, 64);
    if (!IsValidPlacementMatrix(pose.data())) return {};
    const EntityFile* found = nullptr;
    for (int i = 0; i < count; ++i) {
        if (files[i].hash != ReadU32LE(block, key)) continue;
        if (!found || files[i].pack == pack) found = &files[i];
    }
    return found ? std::vector<uint8_t>(data + found->offset, data + found->offset + found->size) : std::vector<uint8_t>{};
}

extern "C" __declspec(dllexport) int usm_placements_v5(
    const Binding* index, int count, const EntityFile* files, int fileCount,
    const uint8_t* data, int length, Placement place) noexcept try {
    std::map<uint32_t, PCMModelRef> models;
    std::map<uint32_t, MeshLocationBinding> global;
    std::map<uint32_t, std::map<uint32_t, MeshLocationBinding>> local;
    for (int i = 0; i < count; ++i) {
        auto b = index[i];
        models.try_emplace(b.pcm);
        if (!b.name) continue;
        MeshLocationBinding binding{b.pcm, b.name, b.offset};
        global.try_emplace(b.name, binding);
        local[b.pack][b.name] = binding;
    }

    int blocks = 0;
    std::map<uint32_t, MeshLocationBinding> bindings = global;
    for (int pos = 0; pos < length; ++blocks) {
        if (length - pos < 8) return -1;
        uint32_t pack, size;
        memcpy(&pack, data + pos, 4);
        memcpy(&size, data + pos + 4, 4);
        pos += 8;
        if (size > static_cast<uint32_t>(length - pos)) return -1;
        std::vector<uint8_t> block(data + pos, data + pos + size);
        pos += size;
        for (auto& b : local[pack]) bindings[b.first] = b.second;
        for (const auto& rec : FindSceneEntityMashRecords(block)) {
            if (rec.mashStart + 0x44 > block.size()) continue;
            int object = 0, bytes = 0, soundTable = 0;
            const int record = static_cast<int>(pos - size + rec.mashStart + (rec.mashStart == rec.sharedMashStart ? 16 : 0));
            if (rec.sharedMashSize >= 16 && (ReadU16LE(block, rec.sharedMashStart + 14) & 8)) {
                size_t end = ReadU32LE(block, rec.sharedMashStart + 8);
                size_t skip = rec.sharedMashStart == rec.mashStart ? 16 : 0;
                if (end >= 16 && end <= rec.sharedMashSize && end - 16 + skip <= rec.mashSize) {
                    object = static_cast<int>(pos - size + rec.mashStart + skip);
                    bytes = static_cast<int>(end - 16);
                    if (rec.sharedMashSize - end >= 124)
                        soundTable = static_cast<int>(pos - size + rec.sharedMashStart + end);
                }
            }
            std::vector<SceneMemberPlacement> members;
            std::array<float, 16> pose{};
            if (auto file = PlacedFile(block, rec, pack, files, fileCount, data, pose); file.size() > 16) {
                BuildConglomerateMemberPlacements(file, {0, file.size(), 0, file.size()}, bindings, models, members);
                for (const auto& part : members) {
                    if (!place(pack, part.meshRef.pcmHash, part.meshRef.meshOffsetInPcm,
                               1, pose.data(), part.mount.data(), 0, 0, 0, record)) return -2;
                }
                continue;
            }
            if (BuildConglomerateMemberPlacements(block, rec, bindings, models, members)
                && !members.empty()) {
                for (const auto& part : members) {
                    if (!place(pack, part.meshRef.pcmHash, part.meshRef.meshOffsetInPcm,
                               1, part.root.data(), part.mount.data(), object, bytes, soundTable, record)) return -2;
                }
                continue;
            }
            auto ref = FindEntityMeshRef(block, rec, bindings, models, {});
            float matrix[16];
            if (ref.pcmHash && FindPlacementMatrixInRange(block, rec.mashStart + 0x44,
                rec.mashStart + rec.mashSize, matrix)) {
                if (!place(pack, ref.pcmHash, ref.meshOffsetInPcm, 0, matrix, nullptr, object, bytes, soundTable, record)) return -2;
            }
        }

        size_t start = 0;
        if (FindLegoMapDataStart(block, start)) {
            for (const auto& rec : FindLegoPlacementRecords(block, start)) {
                auto it = bindings.find(rec.meshHash);
                if (it == bindings.end()) continue;
                auto& ref = it->second;
                float yaw = rec.headingIndex * (3.14159265f / 180.f);
                float c = std::cos(yaw), s = std::sin(yaw);
                const float matrix[] = {c,0,s,0, 0,1,0,0, -s,0,c,0, rec.x,rec.y,rec.z,1};
                if (!place(pack, ref.pcmHash, ref.meshOffsetInPcm, 2, matrix, nullptr, 0, 0, 0, 0)) return -2;
            }
        }
        for (auto& b : local[pack]) bindings[b.first] = global.at(b.first);
    }
    return blocks;
} catch (...) { return -1; }
