using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Scenes;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed class StoryPerson : StoryEntity
{
    public required CarPerson Person { get; init; }
    public required GameEntry Pack { get; init; }
    public required CityLife Life { get; init; }
    public ScriptModule? Script { get; set; }
    public bool Borrowed { get; init; }

    public readonly List<string> Machines = [];
    public string Machine => Machines.Count > 0 ? Machines[^1] : "";
    public readonly Dictionary<string, object> Set = new(StringComparer.OrdinalIgnoreCase);
    public string PathGraph = "";
    public int PathStart = -1;
    public Mind? Before;

    public Brawler Fight => Person.Fight;
    public override Node3D? Body => Person.Body.Root;
    public override bool Valid => !Gone && Person.Active && GodotObject.IsInstanceValid(Person.Body.Root);
    public override bool Stands => true;
    public override Transform3D? HoldsAt => Valid ? Person.Body.HoldsAt : null;

    public override Transform3D Pose
    {
        get
        {
            if (!Valid) return Transform3D.Identity;
            if (Person.InsideCar) return GameSpace.ToGodot(Person.Pose.Orthonormalized());
            var ahead = Person.Forward;
            return Fight.Wall != null ? new Transform3D(Fight.Attitude, Person.Position) : new Transform3D(new Vector3(ahead.Z, 0f, -ahead.X), Vector3.Up, ahead, Person.Position);
        }
        set
        {
            if (!Valid) return;
            Person.Put(value.Origin, value.Basis.Z);
            Person.Body.Show(Person);
            Person.Body.Root.ResetPhysicsInterpolation();
        }
    }

    public override Vector3 Forward
    {
        get => Valid ? Person.Forward : Vector3.Back;
        set => Person.Put(Person.Position, value);
    }

    public override bool Visible
    {
        get => Valid && !Person.Hidden;
        set
        {
            Person.Hidden = !value;
            if (Valid) Person.Body.Root.Visible = value;
        }
    }

    public override float Number(string name) => name.ToUpperInvariant() switch
    {
        "HIT_POINTS" => Fight.Health.Points,
        "MAX_HIT_POINTS" => Fight.Health.Most,
        "SUBDUED_POINTS" => Fight.Health.Tied,
        "GRAVITY" => Fight.Weightless ? 0f : 1f,
        _ => base.Number(name)
    };

    public override void SetNumber(string name, float value)
    {
        switch (name.ToUpperInvariant())
        {
            case "HIT_POINTS": Fight.Health.Set(value); break;
            case "MAX_HIT_POINTS": Fight.Health.Widen(value); break;
            case "GRAVITY": Fight.Weightless = value == 0f; break;
            default: base.SetNumber(name, value); break;
        }
    }

    public override Vector3 Vector(string name) => name.Equals("VELOCITY", StringComparison.OrdinalIgnoreCase) ? Fight.Speed : base.Vector(name);
    public override SceneFigure? Puppet(GameAssets assets) => Valid && Person.Body.Bones is { } bones ? SceneFigure.Over(assets, Person.Body.Model, bones) : null;
    public override void Stage(Vector3 place, Vector3 ahead) => Person.Put(place, ahead);
    public override Tongue Tongue => Person.Body.Mouth.Tongue;
    public override bool Gab(string cue, Cuts cuts, int rank) => Life.Speak(Person, cue, cuts, rank);
    public override bool Wear(uint outfit) => Life.Dress(Person, outfit);
    public override Node3D Hook => Person.Body.Root;

    public StoryEntity? Carrier { get; private set; }
    private Transform3D _held;

    public override void Attach(StoryEntity? parent, Node3D world, bool stay)
    {
        Carrier = parent;
        _held = parent is { Valid: true } && stay ? parent.Pose.AffineInverse() * Pose : Transform3D.Identity;
        if (parent == null) Fight.Rooted = false;
    }

    public void Follow()
    {
        if (Carrier is not { Valid: true } carrier) return;
        Fight.Rooted = true;
        Pose = carrier.Pose * _held;
    }

    public void Carry(Vector3 place, Vector3? forward)
    {
        if (forward is { } way) _held.Basis = Facing(way);
        _held.Origin = place;
    }

    public override void Destroy()
    {
        if (Gone) return;
        Gone = true;
        if (Borrowed) return;
        Person.Heard = null;
        Person.Fight.Finish();
        Person.Acting = null;
        Life.Dismiss(Person);
    }
}
