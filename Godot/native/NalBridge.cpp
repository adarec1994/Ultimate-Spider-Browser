#include "../../source/nal/NalPose.h"
#include "PedPose.h"
#include "TentacleTracks.h"

// Borrow input spans from the mount for the duration of the call. A callback
// consumes one clip at a time, before its sample storage is reused.
using Matrix = std::array<float, 16>;
using ClipSink = int (*)(const char*, int, int, float, const float*, int, const float*);

static std::shared_ptr<NalSkeletonData> ReadRig(const uint8_t* data, int size) {
    return std::make_shared<NalSkeletonData>(ParseNalSkeletonBytes(data, size));
}

extern "C" __declspec(dllexport) int usm_decode_clips_v2(
    const uint8_t* data, int size, const uint8_t* sourceBytes, int sourceSize,
    uint32_t hash, const uint8_t* targetBytes, int targetSize,
    int count, const int* logical, const int* parents, const float* bind,
    ClipSink sink) noexcept try {
    if (!data || size < 64 || !sourceBytes || sourceSize < 124 || !targetBytes ||
        targetSize < 124 || count <= 0 || count > 1024 || !sink) return -1;

    auto target = ReadRig(targetBytes, targetSize);
    auto source = (sourceSize == targetSize && !memcmp(sourceBytes, targetBytes, sourceSize))
        ? target : ReadRig(sourceBytes, sourceSize);
    const bool pedRig = PedPose::isRig(targetBytes, targetSize) && PedPose::isRig(sourceBytes, sourceSize);
    if (!pedRig && !nal_skeleton_pose_inheritable(source.get(), target.get())) return 0;

    // The engine indexes the full logical rig, including attachment nodes that
    // may have no counterpart in the mesh's skin (e.g. Venom).
    int bones = 0;
    for (int i = 0; i < count; ++i) {
        if (logical[i] < 0 || logical[i] >= 1024 || parents[i] >= count) return -1;
        bones = std::max(bones, logical[i] + 1);
    }
    for (const auto& node : target->bone_map) {
        if (node.first >= 1024) return -1;
        bones = std::max(bones, node.first + 1);
    }
    std::vector<Matrix> base(bones), rest, world;
    std::vector<GlbExportQuat> rotations;
    for (auto& m : base) GlbMat4Identity(m.data());
    for (int i = 0; i < count; ++i)
        std::copy_n(bind + 16 * i, 16, base[logical[i]].begin());
    GlbBuildRestLocalMatrices(base, target.get(), rest, rotations);

    const auto file = ParseNalAnimationBytes({data, data + size},
        {{hash, source->name, source}}, nullptr, true, true);
    int emitted = 0;
    TentacleTracks tentacles(*target, bones);
    std::vector<float> poses, curves;
    for (const auto& clip : file.animations) {
        const bool generic = clip.is_gen_anim() && clip.generic_decoded.complete &&
                             !clip.generic_decoded.world_frames.empty();
        const bool ped = pedRig && clip.version == PedPose::Version && size >= 112 &&
                         size_t(clip.offset) <= size_t(size - 112);
        if (!clip.skeleton || (!ped && !generic && (!clip.is_char_anim() || clip.components.empty()))) continue;
        const int frames = ped ? PedPose::read<int32_t>(data + clip.offset + 96) : clip.playback_frame_count();
        if (frames < 1 || frames > 65536) continue;
        if (ped && frames > (size - clip.offset - 112) / 48) continue;
        const int samples = frames + (clip.is_looping() ? 1 : 0);
        if (samples * count > 4000000) continue;
        poses.resize(samples * count * 7);
        if (tentacles.mask)
            curves.assign(TentacleTracks::chains * TentacleTracks::vectors * samples * 3, 0.f);
        bool valid = true;
        for (int t = 0; t < samples && valid; ++t) {
            const int frame = t == frames ? 0 : t;
            if (ped) {
                world.resize(bones);
                if (!PedPose::evaluate(data + clip.offset + 112 + 48*frame, sourceBytes, targetBytes, world)) {
                    valid = false;
                    break;
                }
            } else if (generic)
                GlbBuildGenericAnimationWorldMatricesForFrame(clip, base, frame, world);
            else
                GlbBuildAnimationWorldMatricesForFrame(clip, *target, base, rest, rotations, frame, world);

            if (tentacles.mask)
                tentacles.sample(clip, frame, world, curves.data() + 3*t, samples);

            // Godot animation tracks address local transforms in mesh order.
            // Use the actual Skeleton3D hierarchy, including any omitted nodes.
            for (int i = 0; i < count; ++i) {
                const float* matrix = world[logical[i]].data();
                float inv[16], local[16];
                if (parents[i] >= 0) {
                    if (!InvertMatrix(world[logical[parents[i]]].data(), inv)) { valid = false; break; }
                    GlbMat4Multiply(inv, matrix, local);
                    matrix = local;
                }
                float* key = poses.data() + (i * samples + t) * 7;
                GlbMatrixToTRS(matrix, key, key + 3);
                if (!std::all_of(key, key + 7, [](float v){ return std::isfinite(v); })) {
                    valid = false;
                    break;
                }
                if (t && GlbQuatDotXYZZ(key - 4, key + 3) < 0.0f)
                    for (int j = 3; j < 7; ++j) key[j] = -key[j];
            }
        }
        if (!valid) continue;
        if (!sink(clip.name.c_str(), samples, clip.is_looping(), NAL_PREVIEW_FPS,
                  poses.data(), tentacles.mask, curves.data())) break;
        ++emitted;
    }
    return emitted;
} catch (...) {
    return -1;
}

extern "C" __declspec(dllexport) int usm_mesh_flags(const char* name) noexcept {
    const auto lower = StrToLower(name);
    return (IsWaterMeshName(lower) ? 1 : 0) |
           (IsAdditiveGlowMeshName(lower) ? 2 : 0) |
           (IsNonRenderableMeshName(lower) ? 4 : 0);
}
