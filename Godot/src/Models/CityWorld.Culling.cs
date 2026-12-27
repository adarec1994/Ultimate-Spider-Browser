using Godot;
using System;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private static readonly float[] Reaches = [0f, 15f, 20f, 30f, 40f, 50f, 60f, 70f, 80f, 90f, 100f, 150f, 200f, 280f, 500f, Everywhere];

    private bool _culls = true;
    [Export] public bool ModelCulling
    {
        get => _culls;
        set { if (_culls != value) { _culls = value; Reload(); } }
    }
    [Export] public bool OcclusionCulling { get; set; } = true;
    [Export] public bool AnimationCulling { get; set; } = true;
    internal CityOcclusion? Occlusion { get; private set; }

    private static Shader? _mirrorSea, _plainSea;
    private bool _mirroring;
    private bool _reflects = true;
    [Export] public bool ScreenReflections
    {
        get => _reflects;
        set
        {
            if (_reflects == value) return;
            _reflects = value;
            ReflectSea();
        }
    }

    private void ReflectSea(bool visible = true)
    {
        _mirroring = _reflects && visible;
        _mirrorSea ??= GD.Load<Shader>("res://src/World/Ocean.gdshader");
        _plainSea ??= new Shader { Code = _mirrorSea.Code.Replace("shader_type spatial;", "shader_type spatial;\n#define STILL_WATER") };
        foreach (var water in new[] { _sea, _oldWater })
            if (water != null) water.Shader = _mirroring ? _mirrorSea : _plainSea;
    }

    internal static float Seen(float radius) => MathF.Max(Reaches[WorldIndex.ReachFor(radius)], 10f);

    private float ReachOf(int kind) => !ModelCulling || Detail != LodMode.Automatic || kind == 0 || Reaches[kind] >= Everywhere ? Everywhere : Reaches[kind] * DetailScale;

    private void BuildOcclusion(Node3D[] roots)
    {
        if (Engine.IsEditorHint() || Boxes == null) return;
        Occlusion = new CityOcclusion(Boxes);
        foreach (var root in roots) Occlusion.Add(root);
        RenderingServer.FramePreDraw += HideCovered;
    }

    private void ForgetOcclusion()
    {
        if (Occlusion == null) return;
        Occlusion = null;
        RenderingServer.FramePreDraw -= HideCovered;
    }

    private void Watch(Node node)
    {
        if (node is Traffic.CarView car) Occlusion?.Follow(car, car.Bounds.GetCenter().Y, 0.5f * car.Bounds.Size.Length());
        else if (node is Node3D body && body.FindChildren("*", nameof(Skeleton3D), true, false).Count > 0) Occlusion?.Follow(body, 1f, 1.5f);
    }

    internal bool Rests(Node3D body) => AnimationCulling && Occlusion?.Unwatched(body) == true;

    private void HideCovered()
    {
        if (Occlusion is not { } occlusion || !Loaded || !IsInsideTree() || GetViewport().GetCamera3D() is not { } camera) return;
        LookOut(camera);
        occlusion.Update(camera, OcclusionCulling);
        if (_reflects)
        {
            bool mirror = !OcclusionCulling || occlusion.Reflections(camera.GlobalPosition);
            if (_mirroring != mirror) ReflectSea(mirror);
        }
    }
}
