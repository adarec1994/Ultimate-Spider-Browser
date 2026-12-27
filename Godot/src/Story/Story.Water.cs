using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const string Sinks = "entity_sinks(entity)";
    private readonly HashSet<object> _deep = [], _slipped = [];

    private void Soak()
    {
        if (_arena == null) return;
        if (_hero.Valid && Drops(_hero, _hero.Place, _held)) Tell(Sinks, _machine.IdOf(_hero));
        foreach (var person in _city.Life?.Afoot ?? [])
            if (Drops(person, person.Position, person.Body.Staged)) Tell(Sinks, _machine.IdOf(People.FirstOrDefault(p => p.Person == person) ?? Stray(person)));
        foreach (var walker in _city.Life?.Strolling ?? [])
            if (Drops(walker, walker.Position, false)) Tell(Sinks, _machine.IdOf(new StoryWalker { Name = "", Walker = walker }));
    }

    private bool Drops(object who, Vector3 place, bool staged)
    {
        static bool Enters(HashSet<object> inside, object who, bool now) => now ? inside.Add(who) : inside.Remove(who) && false;
        var at = GameSpace.ToGodot(place);
        bool sinks = Enters(_deep, who, CityWorld.IsDeep(at)) && !staged && _city.IsWater(at);
        return Enters(_slipped, who, _city.IsSlip(at)) || sinks;
    }

    private void Dry()
    {
        bool Lost(object who) => who is CarPerson person ? _city.Life?.Afoot.Contains(person) != true : who is Walker { Active: false };
        _deep.RemoveWhere(Lost);
        _slipped.RemoveWhere(Lost);
    }

    private StoryPerson Stray(CarPerson person) => new() { Name = "", File = "", Person = person, Pack = Pack(Arena)!, Life = _city.Life! };
}

internal sealed class StoryWalker : StoryEntity
{
    public required Walker Walker { get; init; }
    public override bool Valid => !Gone && Walker.Active;
    public override bool Stands => true;
    public override Transform3D Pose { get => new(Facing(Walker.Forward), Walker.Position); set { } }
    public override Vector3 Forward { get => Walker.Forward; set { } }

    public override bool Visible
    {
        get => Valid;
        set
        {
            if (!value) Walker.Remove();
        }
    }
}
