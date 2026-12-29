using Godot;

namespace SpiderBrowser.Models;

internal sealed partial class FigureLight : Node
{
    private static readonly StringName Way = "lamp_way", Tone = "lamp_tone", Base = "lamp_base", Veil = "lamp_veil";
    private Skeleton3D? _bones;
    private Glow _shown = Glow.Day;
    private World3D? _world;
    private int _middle, _parts, _wait;
    private float _veil = 1f, _wanted = 1f, _drawn = 1f;

    public FigureLight() => (Name, ProcessPriority, ProcessMode) = ("Light", 200, ProcessModeEnum.Always);

    public override void _EnterTree()
    {
        _bones = GetParent() as Skeleton3D;
        _world = _bones?.GetWorld3D();
        _middle = System.Math.Max(0, _bones?.FindBone("pelvis") ?? 0);
    }

    public override void _Process(double delta)
    {
        if (_bones is not { } bones || !bones.IsVisibleInTree()) return;
        int parts = bones.GetChildCount();
        var glow = Glow.Day;
        if (CityLamps.Lit is { } lamps && lamps.World == _world && bones.GetBoneCount() > 0)
        {
            var at = bones.GlobalTransform * bones.GetBoneGlobalPose(_middle).Origin;
            glow = lamps.At(at);
            bool fresh = _wait == 0;
            if (--_wait <= 0)
            {
                (_wait, _wanted) = (6 + (int)(GetInstanceId() >> 24) % 4, lamps.Veil(at) * (Air.Shade < 1f && !lamps.Roofed(at) ? Air.Shade : 1f));
                for (int i = 0; i < parts; ++i)
                    if (bones.GetChild(i) is GeometryInstance3D { Layers: var layers } part && (layers & (Scenes.ScenePage.World | PaintedLight.Casts)) == Scenes.ScenePage.World) part.Layers = layers | PaintedLight.Casts;
            }
            _veil = fresh ? _wanted : Mathf.MoveToward(_veil, _wanted, 2f * (float)delta);
        }
        if (parts == _parts && glow.Like(_shown) && Mathf.Abs(_veil - _drawn) < 0.004f) return;
        (_shown, _parts, _drawn) = (glow, parts, _veil);
        for (int i = 0; i < parts; ++i)
        {
            if (bones.GetChild(i) is not GeometryInstance3D part) continue;
            part.SetInstanceShaderParameter(Way, glow.Way);
            part.SetInstanceShaderParameter(Tone, glow.Tone);
            part.SetInstanceShaderParameter(Base, glow.Base);
            part.SetInstanceShaderParameter(Veil, _veil);
        }
    }
}
