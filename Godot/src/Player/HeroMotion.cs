using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using Map = Godot.Collections.Dictionary;

namespace SpiderBrowser.Player;

public partial class HeroMotion : AnimationTree
{
    private const int Columns = 12;
    private const string SwingBlend = "parameters/Swing_Cycle_A/Poses/blend_position";
    private const string WallBlend = "parameters/Wall_Run/blend_position";

    public AnimationNodeStateMachine Graph { get; } = new();
    public AnimationNodeStateMachinePlayback Playback { get; private set; } = null!;
    public string Selected { get; private set; } = "";
    public Map Clips { get; } = new();
    internal IReadOnlyDictionary<string, uint> Flags { get; set; } = new Dictionary<string, uint>();
    internal Dictionary<string, ClipSignal[]> ClipSignals { get; set; } = [];
    internal Func<string, IReadOnlyDictionary<string, ClipSignal[]>>? Learn { get; set; }
    internal HashSet<string> Homes { get; } = [];
    private readonly Dictionary<string, (Animation Clip, string Name)> _animations = [];
    private readonly Dictionary<string, float> _lead = [];
    private readonly Dictionary<string, RootPath?> _paths = [];
    private readonly Dictionary<string, EyePath?> _eyes = [];
    private readonly HashSet<(string, string)> _links = [];
    private readonly List<ClipSignal> _due = [];
    private string _heard = "", _centre = "";
    private float _clock = -1f;

    private static AnimationNodeAnimation Leaf(string clip) => new() { Animation = clip };

    private void Insert(string state, AnimationRootNode node, string clip)
    {
        int i = _animations.Count;
        Graph.AddNode(state, node, new Vector2(340 + i % Columns * 320, 100 + i / Columns * 110));
        Clips[state] = clip;
        _animations[state] = (_player.GetAnimation(clip), clip);
    }

    private AnimationPlayer _player = null!;

    private void Link(string source, string target)
    {
        if (!_links.Add((source, target))) return;
        Graph.AddTransition(source, target, new AnimationNodeStateMachineTransition
        {
            XfadeTime = BlendTime(target), Reset = true
        });
    }

    private static AnimationNodeBlendTree SwingCycle(AnimationNodeBlendSpace1D poses, string[] clips)
    {
        poses.MaxSpace = 13f;
        poses.AddBlendPoint(Leaf(clips[0]), 12f, -1, "wrap0");
        poses.AddBlendPoint(Leaf(clips[2]), 13f, -1, "wrap2");
        var cycle = new AnimationNodeBlendTree();
        cycle.AddNode("Poses", poses, new Vector2(-320, 100));
        cycle.AddNode("Hold", new AnimationNodeTimeScale(), new Vector2(50, 100));
        cycle.ConnectNode("Hold", 0, "Poses");
        cycle.ConnectNode("output", 0, "Hold");
        return cycle;
    }

    internal void Configure(Map bindings, IReadOnlyDictionary<string, string[]> transitions, Map? swingRules)
    {
        if (swingRules != null)
        {
            foreach (var (state, frames) in swingRules["lead_frames"].AsGodotDictionary())
                _lead[state.AsString()] = frames.AsSingle() / 30f;
            foreach (var rule in swingRules["Swing_Launch"].AsGodotArray())
                foreach (var state in rule.AsGodotDictionary()["choices"].AsGodotDictionary().Keys)
                    _lead[state.AsString()] = _lead["Swing_Launch"];
        }
        _player = GetNode<AnimationPlayer>(AnimPlayer);
        CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        var used = new HashSet<string>();
        foreach (var (key, value) in bindings)
        {
            string state = key.AsString();
            if (value.VariantType != Variant.Type.PackedStringArray)
            {
                Insert(state, Leaf(value.AsString()), value.AsString());
                used.Add(value.AsString());
                continue;
            }
            string[] clips = value.AsStringArray();
            var blend = new AnimationNodeBlendSpace1D { MinSpace = 0f, MaxSpace = clips.Length - 1, SyncMode = AnimationNodeBlendSpace1D.SyncModeEnum.Independent };
            for (int i = 0; i < clips.Length; i++)
            {
                blend.AddBlendPoint(Leaf(clips[i]), i, -1, clips[i]);
                used.Add(clips[i]);
            }
            if (state == "Wall_Run") _centre = clips[clips.Length / 2];
            Insert(state, state == "Swing_Cycle_A" ? SwingCycle(blend, clips) : blend, clips[0]);
        }
        foreach (string clip in _player.GetAnimationList())
            if (clip != "RESET" && !used.Contains(clip) && !Graph.HasNode(clip)) Insert(clip, Leaf(clip), clip);
        foreach (var (state, targets) in transitions)
            foreach (string target in targets)
                if (target != state) Link(state, target);
        Link("Start", "idle");
        TreeRoot = Graph;
        if (Graph.HasNode("Swing_Cycle_A")) Set("parameters/Swing_Cycle_A/Hold/scale", 0f);
        Active = true;
        Playback = Get("parameters/playback").As<AnimationNodeStateMachinePlayback>();
        Snap("idle");
    }

    internal bool Has(string state) => _animations.ContainsKey(state);
    public Animation? ClipFor(string state) => _animations.GetValueOrDefault(state).Clip;
    public float Duration(string state) => _animations.TryGetValue(state, out var played) ? (float)played.Clip.Length : 0f;
    internal bool Loops(string state) => ClipFor(state) is { } clip && clip.LoopMode != Animation.LoopModeEnum.None;
    public float TimeToCycle(string state) => MathF.Max(0f, Duration(state) - _lead.GetValueOrDefault(state));

    public float BlendTime(string state)
    {
        uint flags = Flags.GetValueOrDefault(state);
        if ((flags & 0x20) != 0) return 0f;
        if ((flags & 0x40) != 0) return 0.13333f;
        if ((flags & 0x80) != 0) return 0.26666f;
        if ((flags & 0x100) == 0) return 0f;
        return MathF.Min((state == "Swing_Cycle_A" ? 5f : Duration(state)) * 0.2f, 0.26666f);
    }

    internal float StrideSpeed(string state, float fallback)
    {
        if (ClipFor(state) is not { } clip) return fallback;
        return clip.HasMeta("forward_distance") ? clip.GetMeta("forward_distance").AsSingle() / (float)clip.Length : fallback;
    }

    internal float[] Times(string state, string kind)
    {
        if (ClipFor(state) is not { } clip) return [];
        Know(clip);
        return clip.HasMeta(kind) ? clip.GetMeta(kind).AsFloat32Array() : [];
    }

    private void Know(Animation clip)
    {
        if (Learn == null || !clip.HasMeta(CharacterAnimations.Home) || clip.GetMeta(CharacterAnimations.Home).AsString() is not { Length: > 0 } home || !Homes.Add(home)) return;
        foreach (var (name, found) in Learn(home)) ClipSignals.TryAdd(name, found);
    }

    internal float[] ActionTimes(string state) => Times(state, "action_times");

    internal ClipSignal[] Signals(string state)
    {
        if (!_animations.TryGetValue(state, out var played)) return [];
        if (_heard != state && played.Clip != null) Know(played.Clip);
        return ClipSignals.GetValueOrDefault(state == "Wall_Run" ? _centre : played.Name, []);
    }

    internal RootPath? Path(string state)
    {
        if (!_paths.TryGetValue(state, out var path)) _paths[state] = path = RootPath.Of(ClipFor(state));
        return path;
    }

    internal EyePath? Eye
    {
        get
        {
            string state = Playback.GetCurrentNode();
            if (!_eyes.TryGetValue(state, out var eye)) _eyes[state] = eye = EyePath.Of(ClipFor(state));
            return eye;
        }
    }

    internal Vector3 EndRoot(string state)
    {
        if (ClipFor(state) is not { } clip) return Vector3.Zero;
        for (int track = 0; track < clip.GetTrackCount(); track++)
            if (clip.TrackGetType(track) == Animation.TrackType.Position3D
                && clip.TrackGetPath(track).GetSubName(0) == "pelvis")
                return clip.PositionTrackInterpolate(track, clip.Length);
        return Vector3.Zero;
    }

    internal float Position => (float)Playback.GetCurrentPlayPosition() + 0.00001f;
    internal bool Finished(string state) => Position >= Duration(state);

    public void Snap(string state)
    {
        if (!Graph.HasNode(state)) return;
        Restart(state);
        Selected = state;
        Advance(0);
    }

    internal void Restart(string state)
    {
        Playback.Start(state);
        _heard = "";
    }

    internal void Step(string state, float dt, float speed = 1f, float blend = 0f, bool strike = false)
    {
        if (!Graph.HasNode(state)) state = "idle";
        if (state != Selected)
        {
            if (BlendTime(state) <= 0f) Snap(state);
            else
            {
                Link(Selected, state);
                Playback.Travel(state);
                Selected = state;
                if (strike) Advance(0);
            }
        }
        if (state == "Swing_Cycle_A") Set(SwingBlend, blend);
        else if (state == "Wall_Run") Set(WallBlend, blend);
        Advance(dt * speed);
        if (strike && Playback.GetCurrentNode() != state) Snap(state);
    }

    internal List<ClipSignal> TakeSignals()
    {
        _due.Clear();
        string state = Playback.GetCurrentNode();
        float now = Position;
        var signals = Signals(state);
        if (state != _heard)
        {
            _heard = state;
            _clock = -1f;
        }
        else if (now < _clock)
        {
            var clip = ClipFor(state);
            if (clip != null && clip.LoopMode != Animation.LoopModeEnum.None && clip.Length - _clock < 0.15f)
                foreach (var signal in signals)
                    if (signal.Time > _clock) _due.Add(signal);
            _clock = -1f;
        }
        foreach (var signal in signals)
            if (signal.Time > _clock && signal.Time <= now) _due.Add(signal);
        _clock = now;
        return _due;
    }
}
