using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private static readonly HashSet<string> Places = new(StringComparer.OrdinalIgnoreCase) { "nullo", "marker", "entity_event" };
    private readonly Node3D _things = new() { Name = "Things", ProcessMode = ProcessModeEnum.Pausable };
    private readonly HashSet<string> _absent = new(StringComparer.OrdinalIgnoreCase);
    private int _count;

    private delegate void Motion(StoryEntity entity, float share, float part);

    internal IReadOnlyList<StoryEntity> Entities => _entities;

    internal StoryEntity? Create(ScriptModule? owner, string path, string? name = null)
    {
        string? from = null;
        if (path.IndexOf(':') is var colon and > 0) (from, path) = (path[..colon], path[(colon + 1)..]);
        string file = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        name = string.IsNullOrEmpty(name) ? $"{file}_{++_count}" : name;
        var pack = Pack(from) ?? Home(owner, GameAssets.Hash(file));
        var home = _assets.Find(Inside(pack), 4, GameAssets.Hash(file)) is { } source ? HomeOf(source) : null;
        StoryEntity made;
        if (Places.Contains(file)) made = Thing(new Node3D());
        else if (!Echoes && Cast(owner, pack, path, file, name) is { } actor) made = actor;
        else
        {
            uint hash = GameAssets.Hash(file);
            var effect = GameEffect.Create(_assets, _assets.Find(Inside(pack), 4, hash), quiet: true);
            Node3D? model = _assets.Find(Inside(pack), 21, hash) is { } mesh ? _assets.Whole(mesh) : null;
            if (model is MeshInstance3D beam && file.Equals("us_fx_light_beam_b", StringComparison.OrdinalIgnoreCase))
                PcmShader.MissionBeam(beam);
            if (effect == null && model == null && _assets.Find(Inside(pack), 4, hash) is { } entity && Figure(entity) is { Body: { } body } figure)
            {
                _things.AddChild(body);
                made = new StoryFigure { Name = name, File = path, Owner = owner, Body = body, Figure = figure, Home = home, Spec = (NameOf(pack), path) };
                _entities.Add(made);
                return made;
            }
            if (effect == null && model == null && _absent.Add(file)) GD.Print($"[Story] There is no {path}.");
            if (effect != null)
            {
                effect.Kept = true;
                if (model != null) effect.AddChild(model);
            }
            made = Thing(effect ?? model ?? new Node3D());
            if (effect == null && model != null && EffectNoise.Of(_assets, _assets.Find(Inside(pack), 4, hash)) is { } noise) model.AddChild(noise);
            if (_assets.Find(Inside(pack), 4, hash) is { } says)
            {
                LampHolder.Hang(made.Body!, says);
                if (model != null) made = Solidify(made, says, owner);
                if (!Echoes && ScriptOf(says) is { } script && Role(owner, HomeOf(says) ?? pack, script) is { } role) made.Own = _machine.Make(role, "ENX_MASTER_OBJECT", _machine.IdOf(made));
            }
        }
        (made.Home, made.Spec) = (home, (NameOf(pack), path));
        _entities.Add(made);
        return made;

        SpiderBrowser.Scenes.SceneFigure? Figure(GameEntry entity)
        {
            try { return SpiderBrowser.Scenes.SceneFigure.Of(_assets, entity, _count); }
            catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or ArgumentException) { return null; }
        }

        StoryEntity Thing(Node3D body)
        {
            _things.AddChild(body);
            return new StoryEntity { Name = name, File = path, Owner = owner, Body = body };
        }
    }

    private static string NameOf(GameEntry pack) => System.IO.Path.GetFileNameWithoutExtension(pack.Name).ToUpperInvariant();

    private readonly Dictionary<GameEntry, GameEntry?> _scripts = [];

    private GameEntry? ScriptOf(GameEntry thing)
    {
        const uint Script = 15;
        if (_scripts.TryGetValue(thing, out var known)) return known;
        byte[] data = thing.ReadBytes(1 << 20);
        for (int at = 0; known == null && at <= data.Length - 8; at += 4)
            if (BitConverter.ToUInt32(data, at + 4) == Script && BitConverter.ToUInt32(data, at) is var name and > 0xFFFF && _assets.Mount.HashNames.ContainsKey(name))
                known = _assets.Find(thing, (int)Script, name);
        return _scripts[thing] = known;
    }

    private GameEntry Home(ScriptModule? owner, uint hash)
    {
        const uint Entity = 4, Mesh = 21;
        var own = owner?.Mission as Mission is { } mission ? Pack("PK_" + mission.Script) : null;
        bool Has(GameEntry pack) => pack.Children.Any(e => e.Hash == hash && e.Type is Entity or Mesh);
        if (owner?.Pack is { } brought && Has(brought)) return brought;
        if (own == null || !Has(own))
            foreach (string name in Enumerable.Reverse(_packs))
                if (Pack(name) is { } pushed && Has(pushed)) return pushed;
        return own ?? Pack(Arena)!;
    }

    internal GameEntry? Pack(string? name) =>
        name != null && _assets.TryGet($"game://packs/pc/{name.ToUpperInvariant()}.PCPACK", out var pack) ? pack : null;

    internal static GameEntry Inside(GameEntry pack) => pack.Children.Count > 0 ? pack.Children[0] : pack;

    internal StoryEntity? FindEntity(string name)
    {
        if (name.Equals("HERO", StringComparison.OrdinalIgnoreCase)) return Lead.Valid ? Lead : null;
        if (name.Equals("CHASE_CAM", StringComparison.OrdinalIgnoreCase)) return Camera();
        return _entities.LastOrDefault(e => e.Valid && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Standing(name);
    }

    internal bool Raining => _entities.Exists(e => e.Valid && e.Name.Equals("rain_particles", StringComparison.OrdinalIgnoreCase));

    internal StoryTrigger? FindTrigger(string name) => _triggers.LastOrDefault(t => !t.Gone && t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? Built(name);

    private StoryEntity? Standing(string name)
    {
        if ((_city.Take(name) ?? _city.Mark(name)) is not { } node) return null;
        if (_city.WardOf(node) is { } ward) return Warded(name, node, ward);
        var found = new StoryEntity { Name = name, File = name, Body = node, Standing = true, Loses = _city.Lose };
        _entities.Add(found);
        _borrowed[found] = node;
        return found;
    }

    private readonly Dictionary<StoryEntity, Node3D> _borrowed = [];

    private StoryWard Warded(string name, Node3D node, PropDamage.Ward ward)
    {
        var made = new StoryWard { Name = name, File = name, Body = node, Standing = true, Ward = ward, Loses = _city.Lose };
        _entities.Add(made);
        _borrowed[made] = node;
        ward.Told = what => _machine.Raise("entity::" + what, made);
        if (ward.Script == 0 || Pack(Arena) is not { } home || _assets.Find(Inside(home), 15, ward.Script) is not { } script || Role(null, home, script) is not { } role) return made;
        made.Own = _machine.Make(role, "ENX_MASTER_OBJECT", _machine.IdOf(made));
        ward.Rammed = (by, speed) =>
        {
            if (_city.Life is { } life && by is Ride ride) Collides(CarOf(ride) ?? new StoryCar { Name = "", File = "", Ride = ride, Life = life }, made, made.Own, GameSpace.ToGodot(speed), Vector3.Zero);
        };
        return made;
    }

    private Dictionary<string, (Vector3 Centre, Plane[] Sides)>? _built;

    private StoryTrigger? Built(string name)
    {
        if (_built == null)
        {
            _built = new(StringComparer.OrdinalIgnoreCase);
            byte[] data = Pack(Arena) is { } pack && _assets.Find(Inside(pack), 14, GameAssets.Hash(Arena)) is { } entry ? entry.ReadBytes(1 << 20) : [];
            const int size = 168;
            for (int at = 8; at + size <= data.Length; at += size)
            {
                float F(int offset) => BitConverter.ToSingle(data, at + offset);
                int end = Array.IndexOf<byte>(data, 0, at, 32);
                var sides = Enumerable.Range(0, 6).Select(i => new Plane(F(36 + i * 16), F(40 + i * 16), F(44 + i * 16), F(48 + i * 16))).ToArray();
                _built[System.Text.Encoding.ASCII.GetString(data, at, (end < 0 ? at + 32 : end) - at)] = (new(F(156), F(160), F(164)), sides);
            }
        }
        if (!_built.TryGetValue(name, out var box)) return null;
        var trigger = new StoryTrigger { Name = name, Centre = box.Centre, Sides = box.Sides };
        _triggers.Add(trigger);
        return trigger;
    }

    public Variant Whereabouts(string name) => FindEntity(name) is { } thing ? GameSpace.ToGodot(thing.Place) : FindTrigger(name) is { } trigger ? GameSpace.ToGodot(trigger.Middle) : default(Variant);

    private StoryTrigger Trigger(ScriptModule owner, string name, Vector3 centre, StoryEntity? around, float radius)
    {
        var trigger = new StoryTrigger { Name = name, Centre = centre, Around = around, Radius = radius, Owner = owner };
        _triggers.Add(trigger);
        return trigger;
    }

    internal bool Blocked(Vector3 from, Vector3 to, uint layers = 1) => Hit(from, to, layers) != null;

    internal (Vector3 Point, Vector3 Normal)? Hit(Vector3 from, Vector3 to, uint layers = 1)
    {
        if (from.IsEqualApprox(to) || !IsInsideTree()) return null;
        using var query = PhysicsRayQueryParameters3D.Create(GameSpace.ToGodot(from), GameSpace.ToGodot(to), layers);
        if (_hero.Player is { } hero) query.Exclude = [hero.GetRid()];
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? null : (GameSpace.ToGodot(hit["position"].AsVector3()), GameSpace.ToGodot(hit["normal"].AsVector3()));
    }

    internal void DistrictsAround(Vector3 place, float reach, List<string> districts) => _hoods?.Around(place, reach, districts);

    internal int HeroKind => Beastly ? 2 : _city.HeroPack is "PETER_PARKER" or "PETER_HOODED" ? 3 : 1;

    internal StoryEntity? Watched { get => _watched is { Valid: true } ? _watched : null; private set => _watched = value; }
    internal StoryEntity? Shadowed { get => _shadowed is { Valid: true } and not StoryHero ? _shadowed : null; private set => _shadowed = value; }
    private StoryEntity? _watched, _shadowed;

    internal void DressAs(string costume)
    {
        _machine.Raise("entity::SWAP_HERO", _hero);
        _city.Become(Meant(costume));
    }

    private void Over(string name, Func<ScriptCall, (float Time, Motion Motion)> read) => _library.Wait(name, c =>
    {
        var entity = c.Thing<StoryEntity>();
        var (time, motion) = read(c);
        if (entity is not { Valid: true }) return true;
        if (time <= 0f)
        {
            motion(entity, 1f, 1f);
            return true;
        }
        if (c.First)
        {
            c.Memory = time;
            return false;
        }
        float left = c.Memory is float rest ? rest : time, step = Math.Min(_machine.Step, left);
        motion(entity, step / left, step / time);
        c.Memory = left -= step;
        return left <= 0.0001f;
    });

    private static Basis Turned(Vector3 axis, float angle) => axis.IsZeroApprox() ? Basis.Identity : new Basis(axis.Normalized(), -angle);

    private void AddThings()
    {
        AddChild(_things);
        var add = _library.Add;
        void On(string name, Action<StoryEntity, ScriptCall> action) => add("entity." + name, c =>
        {
            if (c.Thing<StoryEntity>() is { Valid: true } entity) action(entity, c);
        });
        void Ask(string name, Func<StoryEntity?, float> answer) => add("entity." + name, c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.Return(answer(entity is { Valid: true } ? entity : null));
        });
        void Point(string name, Func<StoryEntity, Vector3> answer) => add("entity." + name, c =>
            c.Return(c.Thing<StoryEntity>() is { Valid: true } entity ? answer(entity) : Vector3.Zero));

        add("create_entity(str)", c => c.ReturnThing(Create(c.Thread.Instance.Module, c.Text())));
        add("create_entity(str,str)", c =>
        {
            string path = c.Text();
            c.ReturnThing(Create(c.Thread.Instance.Module, path, c.Text()));
        });
        add("create_time_limited_entity(str,num)", c =>
        {
            var made = Create(c.Thread.Instance.Module, c.Text());
            if (made != null) made.Until = _now + c.Number();
            c.ReturnThing(made);
        });
        add("destroy_entity(entity)", c =>
        {
            if (c.Thing<StoryEntity>() is not { } thing) return;
            if (thing is { Own: not null, Valid: true, Standing: false } and not (StoryPerson or StoryCar)) thing.Until = _now;
            else thing.Destroy();
        });
        add("item.get_visual_item()", c =>
        {
            var item = c.Thing<StoryEntity>();
            c.ReturnThing(_items.Values.FirstOrDefault(t => t != null && t.Thing == item)?.Look);
        });
        add("find_entity(str)", c =>
        {
            var found = FindEntity(c.Text());
            if (found is { Standing: true }) found.Asker ??= c.Thread.Instance.Module;
            c.ReturnThing(found);
        });
        add("entity_exists(str)", c => c.Return(FindEntity(c.Text()) != null));
        add("find_entities_in_radius(entity_list,vector3d,num,num)", c =>
        {
            var list = c.Thing<StoryList<StoryEntity?>>();
            var at = c.Point();
            float radius = c.Number();
            int kinds = Math.Max(1, c.Whole());
            if ((kinds & 1) != 0)
                foreach (var (hash, _) in _city.MarksAround(GameSpace.ToGodot(at), radius).ToArray())
                    if (_assets.Mount.HashNames.TryGetValue(hash, out var name)) FindEntity(name);
            var found = _entities.Append(_hero).Where(e => e.Valid && e.Place.DistanceTo(at) <= radius && ((kinds & 1) != 0 || (kinds & 10) != 0 && e is StoryPerson or StoryHero or StoryCar)).ToList();
            if ((kinds & 10) != 0 && _city.Life is { } life)
                found.AddRange([.. life.CarsAround(at, radius).Where(r => CarOf(r) == null).Select(r => Stranger(r, life)), .. life.PeopleAround(at, radius).Select(Passer)]);
            list?.Items.AddRange(found);
            c.Return((float)found.Count);
        });
        Ask("is_valid()", e => e != null ? 1f : 0f);
        add("entity.operator==(entity)", c => c.Return(c.Thing() == c.Thing()));
        add("entity.operator!=(entity)", c => c.Return(c.Thing() != c.Thing()));
        add("entity.get_debug_name()", c => c.Return(c.Thing<StoryEntity>()?.Name ?? ""));
        add("entity.get_hash_name()", c => c.Return(HashOf(c.Thing<StoryEntity>()?.Name ?? "")));

        add("entity.get_abs_position()", c =>
        {
            var who = c.Thing<StoryEntity>();
            var lent = who == _hero && Lent is { } mate && c.Thread.Code?.Name.StartsWith("watch_for_hero", StringComparison.OrdinalIgnoreCase) == true ? mate : null;
            c.Return(lent != null ? lent.Place : who is { Valid: true } ? who.Place : Vector3.Zero);
        });
        Point("get_rel_position()", e => e.Parent == null ? e.Place : e.Relative.Origin);
        Point("get_facing()", e => e.Forward);
        Point("get_z_facing()", e => e.Pose.Basis.Z);
        Point("get_x_facing()", e => e.Pose.Basis.X);
        Point("get_y_facing()", e => e.Pose.Basis.Y);
        On("set_rel_position(vector3d)", (e, c) =>
        {
            if (e.Parent == null) e.Place = c.Point();
            else e.Relative = e.Relative with { Origin = c.Point() };
        });
        On("teleport_to_point(vector3d)", (e, c) => e.Place = c.Point());
        On("set_facing(vector3d,vector3d)", (e, c) =>
        {
            var forward = c.Point();
            e.Pose = new Transform3D(StoryEntity.Facing(forward, c.Point()), e.Place);
        });
        On("set_po_facing(vector3d)", (e, c) =>
        {
            var forward = c.Point();
            if (!forward.IsZeroApprox()) e.Pose = new Transform3D(StoryEntity.Facing(forward), e.Place);
        });
        static void FaceXZ(StoryEntity e, Vector3 forward)
        {
            forward.Y = 0f;
            if (!forward.IsZeroApprox()) e.Forward = forward;
        }
        On("set_xz_facing(vector3d)", (e, c) => FaceXZ(e, c.Point()));
        On("set_abs_xz_facing(vector3d)", (e, c) => FaceXZ(e, c.Point() - e.Place));
        On("look_at(vector3d)", (e, c) =>
        {
            var to = c.Point() - e.Place;
            if (!to.IsZeroApprox()) e.Forward = to;
        });
        On("randomize_position(vector3d,num,num,num)", (e, c) =>
        {
            const int Tries = 50;
            var at = c.Point();
            float far = c.Number(), slack = c.Number(), high = c.Number();
            for (int i = 0; i < Tries; ++i)
            {
                var spot = at + new Vector3(far * _random.NextSingle(), high, 0f).Rotated(Vector3.Up, Mathf.Tau * _random.NextSingle());
                if (_city.Life?.Walked(spot, 2f) is not { } ground || MathF.Abs(at.Y - ground) > slack) continue;
                e.Place = spot;
                return;
            }
            e.Place = at;
        });
        On("set_parent(entity)", (e, c) => Hang(e, c.Thing<StoryEntity>(), false));
        On("set_parent_rel(entity)", (e, c) => Hang(e, c.Thing<StoryEntity>(), true));
        add("entity.get_member(str)", c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.ReturnThing(entity is { Valid: true } ? entity.Member(c.Text()) : null);
        });
        add("entity.has_member(str)", c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.Return(entity is { Valid: true } && entity.Member(c.Text(), false) != null);
        });
        add("entity.get_district()", c => c.ReturnThing(District(_hoods?.NameAt(c.Thing<StoryEntity>()?.Place ?? Vector3.Zero) ?? "FM")));

        Over("entity.wait_translate(vector3d,num)", c =>
        {
            var way = c.Point();
            return (c.Number(), Shift(way, false));
        });
        Over("entity.wait_translate_WCS(vector3d,num)", c =>
        {
            var way = c.Point();
            return (c.Number(), Shift(way, true));
        });
        Over("entity.wait_rotate(vector3d,num,num)", c =>
        {
            var axis = c.Point();
            float angle = c.Number();
            return (c.Number(), (e, _, part) =>
            {
                var turn = Turned(axis, angle * part);
                if (e.Parent == null) e.Pose = e.Pose with { Basis = e.Pose.Basis * turn };
                else e.Relative = e.Relative with { Basis = e.Relative.Basis * turn };
            });
        });
        static Motion Shift(Vector3 way, bool world) => (e, _, part) =>
        {
            if (e.Parent == null) e.Place += (world ? way : e.Pose.Basis * way) * part;
            else e.Relative = e.Relative with { Origin = e.Relative.Origin + (world ? way : e.Relative.Basis * way) * part };
        };
        On("apply_continuous_rotation(vector3d,num,num)", (e, c) =>
        {
            var axis = c.Point();
            e.Spin = (axis, axis.Length() * c.Number());
        });

        On("set_visible(num)", (e, c) => e.Visible = c.Flag());
        On("set_visible_and_disable_fading(num)", (e, c) => e.Visible = c.Flag());
        Ask("is_visible()", e => e?.Visible == true ? 1f : 0f);
        On("set_render_color(vector3d)", (e, c) => e.Paint(c.Point().Clamp(Vector3.Zero, Vector3.One), null));
        On("set_render_alpha(num)", (e, c) => e.Paint(null, c.Number()));
        Ask("get_render_alpha()", e => e?.Alpha ?? 0f);
        Point("get_render_color()", e => e.Tint);
        On("set_render_scale(vector3d)", (e, c) => e.Scale = c.Point());
        On("set_scale(num)", (e, c) => e.Scale = Vector3.One * c.Number());
        Over("entity.wait_change_render_color(vector3d,num,num)", c =>
        {
            var color = c.Point();
            float alpha = c.Number();
            return (c.Number(), (e, share, _) => e.Paint(e.Tint.Lerp(color, share), Mathf.Lerp(e.Alpha, alpha, share)));
        });
        Over("entity.wait_change_render_scale(vector3d,num)", c =>
        {
            var size = c.Point();
            return (c.Number(), (e, share, _) => e.Scale = e.Scale.Lerp(size, share));
        });
        Over("entity.wait_change_color(vector3d,vector3d,num)", c =>
        {
            var tone = c.Point();
            c.Point();
            return (c.Number(), (e, share, _) =>
            {
                if (e.Body is LampHolder lamp) lamp.Tone = lamp.Tone.Lerp(tone, share);
            });
        });
        Over("entity.wait_change_range(num,num,num)", c =>
        {
            float near = c.Number(), far = c.Number();
            return (c.Number(), (e, share, _) =>
            {
                if (e.Body is LampHolder lamp) lamp.Range = (Mathf.Lerp(lamp.Range.Near, near, share), Mathf.Lerp(lamp.Range.Far, far, share));
            });
        });
        On("set_state(num,num)", (e, c) =>
        {
            int state = c.Whole();
            float value = c.Number();
            if (e.Body is GameEffect effect) effect.Set(state, value);
        });
        On("pre_roll(num)", (e, c) =>
        {
            if (e.Body is GameEffect effect) effect.PreRoll(c.Number());
        });
        On("set_distance_clip(num)", (e, c) =>
        {
            if (e.Body is GameEffect effect) effect.Clip = c.Number();
        });
        add("pre_roll_all_pfx(num)", c =>
        {
            float seconds = c.Number();
            foreach (var entity in _entities)
                if (entity.Body is GameEffect effect) effect.PreRoll(seconds);
        });
        foreach (string nothing in new[] { "set_hires_shadow(num)", "set_ignore_limbo(num)",
            "compute_sector()", "disable_fading()" }) add("entity." + nothing, _ => { });
        On("set_variant(string_hash)", (e, c) => e.Wear((uint)c.Raw()));
        On("set_crawlable(num)", (e, c) => Slick(e, !c.Flag()));
        On("ifl_lock(num)", (e, c) => e.Film(c.Whole()));
        On("ifl_play()", (e, _) => e.Film(null));
        On("ifl_damage_lock(num)", (e, c) => e.Dent(c.Whole()));
        On("set_member_hidden(num)", (e, c) => e.Visible = !c.Flag());
        Ask("was_occluded_last_frame()", e => e != null && _hero.Valid && Blocked(Camera()?.Place ?? _hero.Place, e.Place) ? 1f : 0f);

        add("entity.get_ifc_num(str)", c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.Return(entity is { Valid: true } ? entity.Number(c.Text()) : 0f);
        });
        On("set_ifc_num(str,num)", (e, c) =>
        {
            string name = c.Text();
            e.SetNumber(name, c.Number());
        });
        add("entity.get_ifc_vec(str)", c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.Return(entity is { Valid: true } ? entity.Vector(c.Text()) : Vector3.Zero);
        });
        On("set_ifc_vec(str,vector3d)", (e, c) =>
        {
            string name = c.Text();
            e.SetVector(name, c.Point());
        });

        add("create_trigger(vector3d,num)", c =>
        {
            var at = c.Point();
            c.ReturnThing(Trigger(c.Thread.Instance.Module, "", at, null, c.Number()));
        });
        add("create_trigger(str,vector3d,num)", c =>
        {
            string name = c.Text();
            var at = c.Point();
            c.ReturnThing(Trigger(c.Thread.Instance.Module, name, at, null, c.Number()));
        });
        add("create_trigger(entity,num)", c =>
        {
            var around = c.Thing<StoryEntity>();
            c.ReturnThing(Trigger(c.Thread.Instance.Module, "", around?.Place ?? Vector3.Zero, around, c.Number()));
        });
        add("destroy_trigger(trigger)", c =>
        {
            if (c.Thing<StoryTrigger>() is { } trigger) trigger.Gone = true;
        });
        add("trigger_is_valid(trigger)", c => c.Return(c.Thing<StoryTrigger>() is { Gone: false }));
        add("find_trigger(str)", c => c.ReturnThing(FindTrigger(c.Text())));
        add("find_trigger(entity)", c =>
        {
            var around = c.Thing<StoryEntity>();
            c.ReturnThing(around == null ? null : _triggers.LastOrDefault(t => !t.Gone && t.Around == around));
        });
        add("signaller.clear_callbacks()", c => _machine.ClearWatches(c.Thing()));
        add("signaller.clear_callback(str)", c => _machine.ClearWatches(c.Thing(), c.Text()));
        add("trigger.contains(entity)", c =>
        {
            var trigger = c.Thing<StoryTrigger>();
            var entity = c.Thing<StoryEntity>();
            c.Return(trigger is { Gone: false } && entity is { Valid: true } && trigger.Holds(entity.Place));
        });
        add("trigger.get_triggered_ent()", c => c.ReturnThing(c.Thing<StoryTrigger>()?.Last));
        void Set(string name, Action<StoryTrigger, ScriptCall> action) => add("trigger." + name, c =>
        {
            if (c.Thing<StoryTrigger>() is { Gone: false } trigger) action(trigger, c);
        });
        Set("set_active(num)", (t, c) => t.Active = c.Flag());
        Set("set_multiple_entrance(num)", (t, c) => t.Again = c.Flag());
        Set("set_use_any_char(num)", (t, c) => t.Anybody = c.Flag());
        Set("set_radius(num)", (t, c) => t.Radius = c.Number());

        add("create_entity_tracker(entity)", c =>
        {
            if (c.Thing<StoryEntity>() is not { Valid: true } target)
            {
                c.Return(0);
                return;
            }
            var tracker = _trackers.FirstOrDefault(t => !t.Gone && t.Target == target);
            if (tracker == null) _trackers.Add(tracker = new StoryTracker { Target = target, Owner = c.Thread.Instance.Module });
            c.ReturnThing(tracker);
        });
        add("destroy_entity_tracker(entity_tracker)", c =>
        {
            if (c.Thing<StoryTracker>() is { } tracker) tracker.Gone = true;
        });
        add("entity_has_entity_tracker(entity)", c =>
        {
            var target = c.Thing();
            c.Return(_trackers.Any(t => !t.Gone && t.Target == target));
        });
        add("entity_get_entity_tracker(entity)", c =>
        {
            var target = c.Thing();
            c.ReturnThing(_trackers.FirstOrDefault(t => !t.Gone && t.Target == target));
        });
        void Track(string name, Action<StoryTracker, ScriptCall> action) => add("entity_tracker." + name, c =>
        {
            if (c.Thing<StoryTracker>() is { } tracker) action(tracker, c);
        });
        Track("set_poi_icon(num)", (t, c) =>
        {
            t.Show(c.Whole());
            if (t.Icon is 1 or 15 or 16) Hud?.Play("FE_MINIMAP_BLIP");
        });
        Track("set_poi_active(num)", (t, c) => t.Pointed = c.Flag());
        Track("set_mini_map_active(num)", (t, c) => t.Mapped = c.Flag());
        Track("set_health_widget_active(num)", (t, c) => t.ShowHealth(c.Flag()));

        add("los_check(vector3d,vector3d)", c =>
        {
            var from = c.Point();
            c.Return(!Blocked(from, c.Point()));
        });
        add("col_check(vector3d,vector3d,num)", c =>
        {
            Vector3 from = c.Point(), to = c.Point();
            _found = Hit(from, to);
            c.Return(_found != null);
        });
        add("get_col_hit_pos()", c => c.Return(_found?.Point ?? Vector3.Zero));
        add("get_col_hit_norm()", c => c.Return(_found?.Normal ?? Vector3.Up));
        add("create_line_info(vector3d,vector3d)", c =>
        {
            var from = c.Point();
            c.ReturnThing(new StoryLine { From = from, To = c.Point() });
        });
        add("destroy_line_info(line_info)", c =>
        {
            if (c.Thing() is { } line) _machine.Forget(line);
        });
        add("line_info.check_collision(num,num)", c =>
        {
            var line = c.Thing<StoryLine>();
            if (line != null) line.Found = Hit(line.From, line.To);
            c.Return(line?.Found != null);
        });
        add("line_info.get_hit_pos()", c => c.Return(c.Thing<StoryLine>()?.Found?.Point ?? Vector3.Zero));
        add("line_info.get_hit_normal()", c => c.Return(c.Thing<StoryLine>()?.Found?.Normal ?? Vector3.Up));
        add("line_info.set_start_pos(vector3d)", c =>
        {
            if (c.Thing<StoryLine>() is { } line) line.From = c.Point();
        });
        add("line_info.set_end_pos(vector3d)", c =>
        {
            if (c.Thing<StoryLine>() is { } line) line.To = c.Point();
        });
        add("calc_launch_vector(vector3d,vector3d,num,entity)", c =>
        {
            Vector3 from = c.Point(), to = c.Point();
            float time = Math.Max(0.01f, c.Number());
            c.Return((to - from) / time + Vector3.Up * 4.905f * time);
        });
        AddActors();
    }

    private (Vector3 Point, Vector3 Normal)? _found;

    private void Turn(float step)
    {
        foreach (var over in _entities.FindAll(e => e.Valid && e.Until is { } until && _now >= until))
        {
            Retire(over);
            over.Destroy();
        }
        foreach (var entity in _entities)
        {
            if (!entity.Valid) continue;
            if (entity.Spin is var (axis, speed) && speed != 0f) entity.Pose = entity.Pose with { Basis = entity.Pose.Basis * Turned(axis, speed * step) };
        }
        AgeDecals();
        Act(step);
    }
}

internal sealed class StoryLine
{
    public Vector3 From, To;
    public (Vector3 Point, Vector3 Normal)? Found;
}
