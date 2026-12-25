#include "../../source/nal/NalPose.h"
#include "ClipGaps.h"
#include "ExtraBones.h"
#include "EyeTrack.h"
#include "PathClips.h"
#include "PedPose.h"
#include "RootTrack.h"
#include "SceneTracks.h"
#include "TentacleTracks.h"

using Matrix = std::array<float, 16>;
using ClipSink = int (*)(const char*, int, int, float, const float*, int, const float*, const float*, const float*);

static std::shared_ptr<NalSkeletonData> ReadRig(const uint8_t* data, int size) {
    return std::make_shared<NalSkeletonData>(ParseNalSkeletonBytes(data, size));
}

extern "C" __declspec(dllexport) int usm_decode_clips_v4(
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

    std::vector<uint8_t> bytes(data, data + size);
    ClipGaps::close(bytes);
    auto file = ParseNalAnimationBytes(bytes, {{hash, source->name, source}}, nullptr, true, true);
    int emitted = 0;
    TentacleTracks tentacles(*target, bones);
    EyeTrack eye(*target);
    std::vector<float> poses, curves, root;
    for (auto& clip : file.animations) {
        if (clip.skeleton) ExtraBones::remap(clip, *source, *target);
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
        eye.begin(samples);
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
            if (!ped && !generic) eye.sample(world, t);

            if (tentacles.mask)
                tentacles.sample(clip, frame, world, curves.data() + 3*t, samples);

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
        const bool carried = generic ? PathClips::readBody(bytes, clip.offset, frames, samples, *clip.skeleton, root) : !ped && RootTrack::read(bytes, clip, samples, root);
        if (!sink(clip.name.c_str(), samples, clip.is_looping(), NAL_PREVIEW_FPS,
                  poses.data(), tentacles.mask, curves.data(), carried ? root.data() : nullptr, eye.keys())) break;
        ++emitted;
    }
    return emitted;
} catch (...) {
    return -1;
}

using PathSink = int (*)(const char*, int, int, float, const float*);

extern "C" __declspec(dllexport) int usm_decode_paths_v1(const uint8_t* data, int size, const uint8_t* rigBytes, int rigSize,
    uint32_t hash, PathSink sink) noexcept try {
    if (!data || size < 64 || !rigBytes || rigSize < 124 || !sink) return -1;
    auto rig = ReadRig(rigBytes, rigSize);
    if (!PathClips::isRig(*rig)) return 0;
    const std::vector<uint8_t> bytes(data, data + size);
    const auto file = ParseNalAnimationBytes(bytes, {{hash, rig->name, rig}}, nullptr, true, true);
    int emitted = 0;
    std::vector<float> keys;
    for (const auto& clip : file.animations) {
        if (!clip.skeleton || !clip.is_gen_anim()) continue;
        const int frames = clip.playback_frame_count();
        if (!PathClips::read(bytes, clip.offset, frames, *rig, keys)) continue;
        if (!sink(clip.name.c_str(), frames, clip.is_looping(), NAL_PREVIEW_FPS, keys.data())) break;
        ++emitted;
    }
    return emitted;
} catch (...) {
    return -1;
}

using EyeSink = void (*)(int, const float*);
extern "C" __declspec(dllexport) int usm_scene_eye_v1(const uint8_t* track, int size, EyeSink sink) noexcept try {
    std::vector<float> keys;
    if (!track || size <= 0 || !sink || !SceneTracks::readEye(track, size_t(size), keys)) return -1;
    sink(int(keys.size() / 9), keys.data());
    return 1;
} catch (...) {
    return -1;
}

using PoseSink = void (*)(int, int, const uint8_t*, const uint8_t*, int);
extern "C" __declspec(dllexport) int usm_scene_poses_v1(const uint8_t* track, int size, const uint8_t* rigBytes, int rigSize, PoseSink sink) noexcept try {
    if (!track || size < 128 || !rigBytes || rigSize < 124 || !sink) return -1;
    const auto rig = ReadRig(rigBytes, rigSize);
    int frames = 0;
    std::vector<uint8_t> poses, records;
    if (rig->generic_default_pose.empty() || !SceneTracks::readPoses(track, size_t(size), *rig, frames, poses, records)) return -1;
    sink(frames, int(rig->generic_default_pose.size()), poses.data(), records.data(), int(records.size()));
    return 1;
} catch (...) {
    return -1;
}

using PanelSink = void (*)(const int*, const char*, const uint32_t*);
extern "C" __declspec(dllexport) int usm_scene_panel_v1(const uint8_t* track, int size, PanelSink sink) noexcept try {
    SceneTracks::Panel panel;
    if (!track || size <= 0 || !sink || !SceneTracks::readPanel(track, size_t(size), panel)) return -1;
    std::vector<int> about = {panel.frames, panel.first, panel.last, panel.count};
    std::string names;
    for (int i = 0; i < SceneTracks::PanelKinds; ++i) {
        about.push_back(panel.order[i]);
        about.push_back(panel.flags[i]);
        names += panel.names[i] + '\t';
    }
    sink(about.data(), names.c_str(), panel.poses.data());
    return 1;
} catch (...) {
    return -1;
}

extern "C" __declspec(dllexport) int usm_mesh_flags(const char* name) noexcept {
    const auto lower = StrToLower(name);
    return (IsWaterMeshName(lower) ? 1 : 0) |
           (IsAdditiveGlowMeshName(lower) ? 2 : 0) |
           (IsNonRenderableMeshName(lower) ? 4 : 0);
}
