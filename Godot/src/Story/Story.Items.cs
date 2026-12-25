using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private sealed class StoryModel : StoryEntity
    {
        public override void Destroy() => Gone = true;
    }

    private sealed record Tool(StoryEntity Thing, ScriptInstance Act, StoryEntity? Look);

    private readonly Dictionary<(CarPerson Who, Arm Arm), Tool?> _items = [];
    private readonly Dictionary<CityLife.Shot, StoryEntity> _flying = [];

    private void Equip(StoryPerson person, ScriptModule? owner)
    {
        foreach (var arm in person.Person.Body.Arms) Fit(person.Person, arm, owner);
        person.Person.Launched = shot => Launched(person, shot);
        person.Person.WentOff = (shot, victim) => WentOff(person, shot, victim);
        person.Life.Shows = Fired;
    }

    private Tool? Fit(CarPerson who, Arm arm, ScriptModule? owner)
    {
        Tool? tool = null;
        if (arm.Script is { } script && HomeOf(arm.Item) is { } pack && Role(owner, pack, script) is { } role)
        {
            var thing = Something(arm.Name, owner);
            var look = who.Body.Holding(arm) is { } model ? new StoryModel { Name = arm.Name, File = thing.File, Owner = owner, Body = model } : null;
            if (_machine.Make(role, "ENX_MASTER_OBJECT", _machine.IdOf(thing)) is { } act) tool = new Tool(thing, act, look);
            else thing.Destroy();
        }
        return _items[(who, arm)] = tool;
    }

    private StoryEntity Something(string name, ScriptModule? owner)
    {
        var body = new Node3D();
        _things.AddChild(body);
        var made = new StoryEntity { Name = name, File = "items\\" + name, Owner = owner, Body = body };
        _entities.Add(made);
        return made;
    }

    private void Fired(CarPerson who, Arm gun, GunMoment moment, object? victim, Vector3 at, Vector3 way)
    {
        if (gun.Act(moment) is not { } function) return;
        if (!_items.TryGetValue((who, gun), out var item) || item is { Act.Module.Gone: true }) item = Fit(who, gun, null);
        if (item == null) return;
        if (moment == GunMoment.Stops) _machine.Call(item.Act, function, _machine.IdOf(item.Thing));
        else Tell(item, function, moment == GunMoment.Fires ? item.Look : Known(victim), at, way);
    }

    private StoryEntity? Known(object? who) => who == null ? null : who == CarPerson.Hero ? _hero : People.FirstOrDefault(p => p.Person == who);

    private void Launched(StoryPerson person, CityLife.Shot shot)
    {
        if (_items.GetValueOrDefault((person.Person, shot.Arm)) is not { } item) return;
        var thing = Something(shot.Arm.Name, person.Owner);
        thing.Place = shot.Place;
        _flying[shot] = thing;
        if (shot.What.OnThrow != "") Tell(item, shot.What.OnThrow, thing, shot.Place, shot.Speed.Normalized());
        if (shot.What.OnFly != "") _machine.Call(item.Act, shot.What.OnFly, _machine.IdOf(person), _machine.IdOf(thing));
    }

    private void WentOff(StoryPerson person, CityLife.Shot shot, object? victim)
    {
        if (_items.GetValueOrDefault((person.Person, shot.Arm)) is not { } item || shot.What.OnBurst == "") return;
        Tell(item, shot.What.OnBurst, Known(victim), shot.Place, -shot.Speed.Normalized());
    }

    private void Tell(Tool item, string function, StoryEntity? whom, Vector3 at, Vector3 way)
    {
        static int C(float value) => BitConverter.SingleToInt32Bits(value);
        _machine.Call(item.Act, function, _machine.IdOf(item.Thing), _machine.IdOf(whom), C(at.X), C(at.Y), C(at.Z), C(way.X), C(way.Y), C(way.Z));
    }

    private void Accompany()
    {
        foreach (var (shot, thing) in _flying.ToArray())
        {
            if (thing.Valid) thing.Pose = new Transform3D(StoryEntity.Facing(shot.Speed), shot.Place);
            if (!shot.Gone) continue;
            _machine.Raise("entity::FADED_OUT", thing);
            thing.Until = _now + 0.5;
            _flying.Remove(shot);
        }
        foreach (var (key, item) in _items.Where(i => !i.Key.Who.Active || i.Value is { Act.Module.Gone: true }).ToArray())
        {
            _items.Remove(key);
            if (item == null) continue;
            _machine.Dismiss(item.Act);
            item.Thing.Destroy();
            Leave(item.Act.Module);
        }
    }
}
