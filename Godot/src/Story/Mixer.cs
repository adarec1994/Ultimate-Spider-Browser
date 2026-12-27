using Godot;
using System;

namespace SpiderBrowser.Story;

internal static class Mixer
{
    private static readonly StringName World = "World", Lines = "Lines", Scenes = "Scenes", Signs = "Signs";
    private static readonly StringName[] Buses = [World, Lines, Scenes, Signs];
    private const string Heard = "Heard";
    private const float Sinking = 0.13333334f, Rising = 0.5f;

    private static bool _scene, _line, _mute;
    private static float _level = 1f, _rate, _dark;

    public static StringName For(string kind)
    {
        foreach (var way in Buses) Ready(way);
        return kind switch { "SCENE" or "MOVIE" => Scenes, "CINEMATIC" => Lines, "INTERFACE" => Signs, _ => World };
    }

    private static void Ready(StringName name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        if (AudioServer.GetBusEffectCount(0) == 0) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter());
        AudioServer.AddBus();
        AudioServer.SetBusName(AudioServer.BusCount - 1, name);
    }

    public static void Hush(bool scene, bool line)
    {
        (_scene, _line) = (scene, line);
        Level();
    }

    private static void Level()
    {
        float light = 1f - _dark, rest = _scene ? 0f : _line ? 0.5f : 1f;
        Set(World, light * _level * rest);
        Set(Signs, light * rest);
        Set(Lines, light * _level * (_scene ? 0f : 1f));
        Set(Scenes, light * _level);
    }

    private static void Set(StringName name, float level)
    {
        if (AudioServer.GetBusIndex(name) is var bus and >= 0) AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(MathF.Max(level, 0.00001f)));
    }

    public static T Join<T>(T player) where T : Node
    {
        player.AddToGroup(Heard);
        return player;
    }

    public static void Stand(SceneTree tree, bool mute)
    {
        Keep(tree, true);
        tree.Paused = true;
        Turn(mute);
    }

    public static void GoOn(SceneTree tree)
    {
        tree.Paused = false;
        Keep(tree, false);
        Turn(false);
    }

    private static void Turn(bool mute)
    {
        _mute = mute;
        _rate = mute ? -_level / Sinking : (1f - _level) / Rising;
    }

    public static bool Step(SceneTree tree, float dt, float dark)
    {
        if (_rate != 0f)
        {
            _level = Math.Clamp(_level + _rate * dt, 0f, 1f);
            if (_level is 0f or 1f) _rate = 0f;
            if (_mute && _level == 0f) Keep(tree, false);
        }
        bool black = dark >= 1f && _dark < 1f;
        _dark = dark;
        Level();
        return black;
    }

    private static void Keep(SceneTree tree, bool on)
    {
        foreach (var node in tree.GetNodesInGroup(Heard))
            if (!on || Stands(node)) node.ProcessMode = on ? Node.ProcessModeEnum.Always : Node.ProcessModeEnum.Inherit;
    }

    private static bool Stands(Node node)
    {
        for (var above = node.GetParent(); above != null; above = above.GetParent())
            if (above.ProcessMode == Node.ProcessModeEnum.Disabled) return false;
        return true;
    }

    public static void Smother(SceneTree tree)
    {
        foreach (var node in tree.GetNodesInGroup(Heard))
            switch (node)
            {
                case AudioStreamPlayer3D { Playing: true, Stream: not AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } } near: near.Stop(); break;
                case AudioStreamPlayer { Playing: true, Stream: not AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } } flat: flat.Stop(); break;
            }
    }

    public static void Reset()
    {
        (_scene, _line, _mute, _level, _rate, _dark) = (false, false, false, 1f, 0f, 0f);
        Level();
    }
}
