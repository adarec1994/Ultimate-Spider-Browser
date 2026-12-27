using Godot;
using SpiderBrowser.Models;

namespace SpiderBrowser.Player;

internal sealed partial class Keepsake : MeshInstance3D
{
    private const float Swift = 9f, Least = 0.02f;
    private SpiderMan _body = null!;
    private Skeleton3D _rig = null!;
    private Handheld _held = null!;
    private string _clip = "";
    private int _hand;
    private float _share;

    internal bool Out => _body.Afar is { } far ? far.Holds
        : _body.Motion is { } motion && _body.States.TryGetValue(motion.Selected, out var clip) && clip.VariantType == Variant.Type.String && clip.AsString() == _clip
            && motion.Position >= _held.From && motion.Position <= _held.To;

    internal static Keepsake? Give(SpiderMan body, Skeleton3D rig, GameAssets assets, GuestKit kit, Handheld held)
    {
        int hand = rig.FindBone("r_hand");
        if (hand < 0 || GuestFigure.Prop(assets, $"{kit.Home}/{held.Art}.res", kit.Clip(held.Art).ToUpperInvariant()) is not { } mesh) return null;
        var kept = new Keepsake { Name = "Keepsake", Mesh = mesh, Visible = false, ProcessMode = ProcessModeEnum.Always, _body = body, _rig = rig, _held = held, _clip = kit.Clip(held.Clip), _hand = hand };
        rig.AddChild(kept);
        return kept;
    }

    public override void _EnterTree() => _rig.SkeletonUpdated += Follow;

    public override void _ExitTree() => _rig.SkeletonUpdated -= Follow;

    public override void _Process(double delta)
    {
        _share = Mathf.MoveToward(_share, Out ? 1f : 0f, Swift * (float)delta);
        Visible = _share > Least;
        if (Visible) Follow();
    }

    private void Follow()
    {
        if (Visible) Transform = _rig.GetBoneGlobalPose(_hand).ScaledLocal(Vector3.One * Mathf.Max(Least, _share));
    }
}
