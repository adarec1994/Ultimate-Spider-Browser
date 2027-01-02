using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Scenes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

internal class StoryEntity
{
    private Node3D? _body;
    private Vector3 _scale = Vector3.One;

    public required string Name { get; init; }
    public string File { get; init; } = "";
    public ScriptModule? Owner { get; init; }
    public bool Gone { get; protected set; }
    public ScriptInstance? Own { get; set; }
    public bool Standing { get; init; }
    public (string Pack, string Path)? Spec { get; set; }

    public virtual Node3D? Body
    {
        get => _body;
        init => _body = value;
    }

    public virtual bool Valid => !Gone && Body is { } body && GodotObject.IsInstanceValid(body);
    public StoryEntity? Parent { get; private set; }

    public Dictionary<string, float> Numbers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Vector3> Points { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, object?> Notes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public virtual float Number(string name) => Numbers.GetValueOrDefault(name);
    public virtual void SetNumber(string name, float value) => Numbers[name] = value;
    public virtual Vector3 Vector(string name) => Points.GetValueOrDefault(name);
    public virtual void SetVector(string name, Vector3 value) => Points[name] = value;

    private SoundTable? _groups;
    private bool _grouped;

    public virtual SoundTable? Groups(GameAssets assets)
    {
        if (_grouped) return _groups;
        _grouped = true;
        string name = File[(File.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name == "" || assets.Find(4, GameAssets.Hash(name)) is not { } entry) return null;
        var table = new SoundTable(assets, []);
        try { table.Read(entry.ReadBytes(16 << 20)); }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or ArgumentException) { return null; }
        return _groups = table;
    }

    private Combat.Handle? _handle;
    private bool _handled;

    public virtual Combat.Handle? Handle(GameAssets assets)
    {
        if (_handled) return _handle;
        _handled = true;
        string name = File[(File.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name != "" && assets.Find(4, GameAssets.Hash(name)) is { } entry) _handle = Combat.Handle.Of(entry.ReadBytes(1 << 20));
        return _handle;
    }

    public virtual bool Rooted { get; set; }

    private Tongue? _tongue;
    public virtual Tongue Tongue => _tongue ??= new();
    public bool Voiced => _tongue != null;
    public virtual bool Gab(string cue, Cuts cuts, int rank) => false;
    public virtual bool Wear(uint outfit) => false;

    public double? Until { get; set; }
    public (Vector3 Axis, float Speed) Spin { get; set; }
    public virtual bool Stands => false;

    private readonly Dictionary<string, StoryMember> _members = new(StringComparer.OrdinalIgnoreCase);

    public StoryMember? Member(string name, bool always = true)
    {
        if (_members.TryGetValue(name, out var member) && member.Valid) return member;
        if (Part(name) is not { } part)
        {
            if (!always) return null;
            part = Hook;
        }
        return _members[name] = new StoryMember { Name = name, Whole = this, Body = part };
    }

    protected virtual Node3D? Part(string name)
    {
        if (!Valid) return null;
        if (LampHolder.On(Body!, name) is { } lamp) return lamp;
        if (Skeleton(Body!) is not { } skeleton) return Body!.FindChild(name, true, false) as Node3D;
        if (skeleton.GetNodeOrNull<BoneAttachment3D>(name.ToUpperInvariant()) is { } piece) return piece;
        int bone = skeleton.FindBone(name);
        if (bone < 0) bone = skeleton.FindBone(ClipSignal.BoneName(name));
        for (int i = 0; bone < 0 && i < skeleton.GetBoneCount(); ++i)
            if (skeleton.GetBoneName(i).Replace('_', ' ').Equals(name.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)) bone = i;
        if (bone < 0) return null;
        var hook = new BoneAttachment3D { Name = $"At{bone}" };
        skeleton.AddChild(hook);
        hook.BoneIdx = bone;
        return hook;
    }

    protected static Skeleton3D? Skeleton(Node node)
    {
        if (node is Skeleton3D skeleton) return skeleton;
        foreach (var child in node.GetChildren())
            if (Skeleton(child) is { } found) return found;
        return null;
    }

    public virtual Transform3D Pose
    {
        get => Valid ? GameSpace.ToGodot(Body!.GlobalTransform.Orthonormalized()) : Transform3D.Identity;
        set
        {
            if (Valid) Body!.GlobalTransform = GameSpace.ToGodot(value).ScaledLocal(_scale);
        }
    }

    public Transform3D Relative
    {
        get => Valid ? GameSpace.ToGodot(Body!.Transform.Orthonormalized()) : Transform3D.Identity;
        set
        {
            if (Valid) Body!.Transform = GameSpace.ToGodot(value).ScaledLocal(_scale);
        }
    }

    public virtual Vector3 Place
    {
        get => Pose.Origin;
        set => Pose = Pose with { Origin = value };
    }

    public virtual Vector3 Forward
    {
        get => Pose.Basis.Z;
        set => Pose = new Transform3D(Facing(value), Place);
    }

    internal static Basis Facing(Vector3 forward, Vector3? up = null)
    {
        if (forward.IsZeroApprox()) return Basis.Identity;
        forward = forward.Normalized();
        var above = up is { } given && !given.IsZeroApprox() ? given.Normalized() : Vector3.Up;
        if (MathF.Abs(forward.Dot(above)) > 0.999f) above = MathF.Abs(forward.Y) > 0.9f ? Vector3.Back : Vector3.Up;
        var side = above.Cross(forward).Normalized();
        return new Basis(side, forward.Cross(side), forward);
    }

    public Vector3 Scale
    {
        get => _scale;
        set
        {
            _scale = new Vector3(Math.Max(value.X, 0.0001f), Math.Max(value.Y, 0.0001f), Math.Max(value.Z, 0.0001f));
            if (Valid) Body!.Scale = _scale;
        }
    }

    public virtual void Film(int? picture)
    {
        if (Body is { } body) FilmReel.Set(body, picture);
    }

    public virtual void Dent(int stage) { }

    public virtual bool Visible
    {
        get => Valid && Body!.Visible;
        set
        {
            if (!Valid) return;
            if (value && Body is GameEffect effect) effect.Restart();
            Body!.Visible = value;
        }
    }

    public Vector3 Tint { get; private set; } = Vector3.One;
    public float Alpha { get; private set; } = 1f;

    public virtual void Paint(Vector3? tint, float? alpha)
    {
        (Tint, Alpha) = (tint ?? Tint, Math.Clamp(alpha ?? Alpha, 0f, 1f));
        if (Valid) Paint(Body!, new Color(Tint.X, Tint.Y, Tint.Z, Alpha));
    }

    private static void Paint(Node node, Color color)
    {
        if (node is GameEffect effect) effect.Tint = color;
        else if (node is MeshInstance3D { Mesh: { } mesh } shape)
            for (int i = 0; i < mesh.GetSurfaceCount(); ++i)
            {
                if (shape.GetSurfaceOverrideMaterial(i) is not ShaderMaterial own)
                {
                    if (shape.GetActiveMaterial(i) is not ShaderMaterial shared) continue;
                    own = (ShaderMaterial)shared.Duplicate();
                    shape.SetSurfaceOverrideMaterial(i, own);
                }
                own.SetShaderParameter("render_color", color);
            }
        foreach (var child in node.GetChildren()) Paint(child, color);
    }

    public virtual void Attach(StoryEntity? parent, Node3D world, bool stay)
    {
        if (!Valid || _body == null) return;
        Parent = parent;
        var target = parent is { Valid: true } ? parent.Hook : world;
        var place = _body.Transform;
        if (!stay && target != world) place.Origin = Vector3.Zero;
        if (_body.GetParent() == target)
        {
            if (!stay) _body.Transform = place;
            return;
        }
        if (_body.IsInsideTree() && target.IsInsideTree()) _body.Reparent(target, stay);
        else
        {
            _body.GetParent()?.RemoveChild(_body);
            target.AddChild(_body);
        }
        if (!stay) _body.Transform = place;
    }

    public virtual Node3D Hook => Body!;

    public virtual SceneFigure? Puppet(GameAssets assets)
    {
        if (!Valid || File == "") return null;
        uint hash = GameAssets.Hash(File[(File.LastIndexOfAny(['\\', '/']) + 1)..]);
        if (assets.Find(21, hash) is not { } mesh) return SceneFigure.Parted(Body!);
        return Skeleton(Body!) is { } bones ? SceneFigure.Over(assets, mesh, bones) : SceneFigure.Of(assets, mesh, Body);
    }

    public virtual void Stage(Vector3 place, Vector3 ahead) => Pose = new Transform3D(Facing(ahead), place);
    public virtual Transform3D? HoldsAt => null;

    public GameEntry? Home { get; set; }

    public ScriptModule? Asker { get; set; }
    public Func<Node3D, bool>? Loses { get; init; }

    public virtual void Destroy()
    {
        Gone = true;
        if (_body != null && GodotObject.IsInstanceValid(_body) && Loses?.Invoke(_body) != true) _body.QueueFree();
        _body = null;
    }

    public override string ToString() => $"{Name} ({File})";
}

internal sealed class StoryFigure : StoryEntity
{
    public required SceneFigure Figure { get; init; }
    public override SceneFigure? Puppet(GameAssets assets) => Valid ? Figure : null;
}

internal sealed class StoryPasser : StoryEntity
{
    public required Combat.IMark Mark { get; init; }
    public override bool Valid => !Gone && Mark.Around;
    public override bool Stands => true;
    public override bool Visible { get => Valid; set { } }
    public override Transform3D Pose { get => new(Facing(Forward), GameSpace.ToGodot(Mark.Place)); set { } }
    public override Vector3 Forward { get => GameSpace.ToGodot(Mark.Ahead); set { } }
}

internal sealed class StoryHero(Func<SpiderMan?> hero) : StoryEntity
{
    public SpiderMan? Player => hero() is { } player && GodotObject.IsInstanceValid(player) ? player : null;
    public override Node3D? Body => Player;
    public override Node3D Hook => Player!.GetNode<Node3D>("Visual");
    public override Transform3D? HoldsAt => Player?.HoldsAt;

    public override Tongue Tongue
    {
        get
        {
            var own = base.Tongue;
            if (Player?.Sounds is { } sounds) sounds.Tongue = own;
            return own;
        }
    }

    public override Transform3D Pose
    {
        get => Player == null ? Transform3D.Identity : GameSpace.ToGodot(Hook.GlobalTransform.Orthonormalized());
        set
        {
            if (Player is not { } player) return;
            player.GlobalPosition = GameSpace.ToGodot(value.Origin) + Vector3.Down * player.Hips;
            var forward = GameSpace.ToGodot(value.Basis.Z).Slide(Vector3.Up);
            if (!forward.IsZeroApprox()) player.Turned(forward.Normalized());
            player.ResetPhysicsInterpolation();
        }
    }

    public override Vector3 Place
    {
        get => Player is { } player ? GameSpace.ToGodot(player.GlobalPosition + Vector3.Up * player.Hips) : Vector3.Zero;
        set => Pose = Pose with { Origin = value };
    }

    public override Vector3 Forward
    {
        get => Player is { } player ? GameSpace.ToGodot(player.Facing) : Vector3.Back;
        set
        {
            if (Player is { } player && !value.Slide(Vector3.Up).IsZeroApprox()) player.Turned(GameSpace.ToGodot(value.Slide(Vector3.Up)).Normalized());
        }
    }

    public override float Number(string name) => name.ToUpperInvariant() switch
    {
        "HIT_POINTS" => Player?.HitPoints ?? 0f,
        "MAX_HIT_POINTS" => Player?.MostHitPoints ?? 0f,
        _ => base.Number(name)
    };

    public override void SetNumber(string name, float value)
    {
        switch (name.ToUpperInvariant())
        {
            case "HIT_POINTS": Player?.SetHitPoints(value); break;
            case "MAX_HIT_POINTS" when Player is Wolverine or Beetle or Electro or Boomerang or Shocker or ShieldAgent or Officer or Mercenary or Gangster or HighRoller or HumanTorch or Octopus: break;
            case "MAX_HIT_POINTS": Player?.Health.Widen(value); break;
            default: base.SetNumber(name, value); break;
        }
    }

    public override SceneFigure? Puppet(GameAssets assets)
    {
        string name = Player is { Huge: true } ? "VENOM" : "ULTIMATE_SPIDERMAN";
        uint hash = GameAssets.Hash(name);
        return Player is { Rig: { } bones } && assets.TryGet($"game://packs/pc/{name}.PCPACK", out var pack) && pack.Children.FirstOrDefault(e => e.Type == 21 && e.Hash == hash) is { } mesh
            ? SceneFigure.Over(assets, mesh, bones) : null;
    }

    public override void Stage(Vector3 place, Vector3 ahead)
    {
        if (Player is not { } player) return;
        player.GlobalPosition = GameSpace.ToGodot(place) + Vector3.Down * player.Hips;
        if (!ahead.Slide(Vector3.Up).IsZeroApprox()) player.Turned(GameSpace.ToGodot(ahead.Slide(Vector3.Up)).Normalized());
    }

    public override bool Stands => true;
    public override SoundTable? Groups(GameAssets assets) => Player?.GetNodeOrNull<HeroSounds>("Foley")?.Table;
    public override void Paint(Vector3? tint, float? alpha) { }
    public override void Attach(StoryEntity? parent, Node3D world, bool stay) { }
    public override void Destroy() { }
}

internal sealed class StoryMember : StoryEntity
{
    public required StoryEntity Whole { get; init; }
    public override bool Valid => base.Valid && Whole.Valid;

    public override bool Visible
    {
        get => Whole is StoryCar { Valid: true } car ? car.Visible && !car.Ride.View.Hidden(Name) : base.Visible;
        set
        {
            if (Whole is StoryCar { Valid: true } car) car.Ride.View.Hide(Name, !value);
            else base.Visible = value;
        }
    }

    public override void Film(int? picture)
    {
        if (Whole is StoryCar car) car.Film(picture);
        else base.Film(picture);
    }

    public override void Paint(Vector3? tint, float? alpha)
    {
        if (Whole is not StoryCar { Valid: true } car) base.Paint(tint, alpha);
        else if (tint is { } colour) car.Ride.View.Coat(Name, new Color(colour.X, colour.Y, colour.Z));
    }

    public override void Dent(int stage)
    {
        if (Whole is StoryCar { Valid: true } car) car.Ride.View.Dent(Name, stage);
    }
    public override void Destroy() { }
}

internal sealed class StoryWard : StoryEntity
{
    public required PropDamage.Ward Ward { get; init; }
    public bool Heavy { get; init; }

    public override float Number(string name) => name.ToUpperInvariant() switch
    {
        "HIT_POINTS" => Ward.Points,
        "MAX_HIT_POINTS" => Ward.Most,
        _ => base.Number(name)
    };

    public override void SetNumber(string name, float value)
    {
        if (name.Equals("HIT_POINTS", StringComparison.OrdinalIgnoreCase)) Ward.Points = value;
        else base.SetNumber(name, value);
    }

    public override void Destroy()
    {
        (Ward.Told, Ward.Rammed) = (null, null);
        if (!Standing) Ward.Forget();
        base.Destroy();
    }
}

internal sealed class StoryTrigger
{
    public string Name = "";
    public Vector3 Centre;
    public StoryEntity? Around;
    public float Radius;
    public Plane[]? Sides;
    public bool Active = true, Anybody, Again, Gone;
    public ScriptModule? Owner;
    public StoryEntity? Last;
    public readonly HashSet<StoryEntity> Inside = [];

    public Vector3 Middle => Around is { Valid: true } ? Around.Place : Centre;

    public bool Holds(Vector3 point)
    {
        if (Sides == null) return point.DistanceSquaredTo(Middle) <= Radius * Radius;
        foreach (var side in Sides) if (side.DistanceTo(point - Middle) > 0f) return false;
        return true;
    }
}

internal sealed class StoryTracker
{
    public const int Enemy = 2, Danger = 5;

    public required StoryEntity Target;
    public ScriptModule? Owner;
    public int Icon { get; private set; } = Enemy;
    public bool Pointed, Mapped = true, Gone;
    public bool HealthShown { get; private set; }
    public int Ring;

    public void Show(int icon)
    {
        if (icon != Icon) (Icon, Mapped, Ring) = (icon, true, icon is 15 or 16 ? 11 : 0);
        ShowHealth(true);
    }

    public void ShowHealth(bool on)
    {
        if (Icon == Enemy) HealthShown = on;
    }
}

internal sealed class StoryAlarm
{
    public StoryEntity? Of;
    public ScriptModule? Owner;
    public Vector3 Place;
    public float Left = 1f;
    public Speaker? Bell;
}

internal sealed class StoryList<T>
{
    public readonly List<T> Items = [];
}

internal sealed class StoryController
{
    public string Name => "CONTROLLER_1";
}

internal sealed class StoryDistrict
{
    public required string Name;
    public required int Id;
    public int Variant;
}
