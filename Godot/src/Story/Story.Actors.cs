using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Traffic;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private MindGraphs? _graphs;
    private readonly Dictionary<(string Pack, string Name), ScriptModule> _roles = [];
    private readonly Dictionary<StoryPerson, (Attack Attack, ScriptInstance Act)> _acts = [];

    private IEnumerable<StoryPerson> People => _entities.OfType<StoryPerson>().Where(p => p.Valid);

    private StoryEntity? Cast(ScriptModule? owner, GameEntry pack, string path, string file, string name)
    {
        if (_city.Life is not { } life || _assets.Find(Inside(pack), 4, GameAssets.Hash(file)) is not { } entity || HomeOf(entity) is not { } home) return null;
        if (path.StartsWith("vehicles", StringComparison.OrdinalIgnoreCase))
        {
            if (Garage(owner, home, path, file, name) is StoryCar car)
            {
                Label(car, entity);
                if (!car.Ride.View.Model.High || ScriptOf(entity) is not { } own || Role(owner, home, own) is not { } part) return car;
                car.Own = _machine.Make(part, "ENX_MASTER_OBJECT", _machine.IdOf(car));
                car.Ride.Scripted = true;
                return car;
            }
        }
        if (life.Invite(home, file) is not { } person) return null;
        var made = new StoryPerson { Name = name, File = path, Owner = owner, Person = person, Pack = home, Life = life };
        person.Spawn(new Vector3(0f, -500f, 0f), Vector3.Back);
        person.Brawl();
        person.Heard = signal => Hears(made, signal);
        person.Acting = (attack, time, dt, lands) => Acts(made, attack, time, dt, lands);
        person.Chores = thing => ChoreOf(made, thing);
        person.Hurls = Hurl;
        person.Asked = (function, with) => Asks(made, function, with);
        person.Finds = thing => FindEntity(thing) is { Valid: true } found ? ((found as StoryPerson)?.Person, found.Pose, found.Number("HIT_POINTS")) : null;
        person.Boxes = (box, at) => FindTrigger(box)?.Holds(at) == true;
        person.Rammed = (ride, speed) => Collides(CarOf(ride) ?? new StoryCar { Name = "", File = "", Ride = ride, Life = life }, made, speed);
        Label(made, entity);
        made.Fight.Team = person.Body.Moves.Team;
        made.Tongue.Team = () => GameAssets.Hash(person.Fight.Team);
        made.Tongue.Respects.UnionWith(person.Body.Moves.Respects);
        Run(made, person.Body.Moves.Machine);
        made.Script = MoveSet.Named(_assets, home, 15, file) is { } script ? Role(owner, home, script) : null;
        Equip(made, owner);
        if (made.Script is { } role) made.Own = _machine.Make(role, "ENX_MASTER_OBJECT", _machine.IdOf(made));
        return made;
    }

    private static void Label(StoryEntity made, GameEntry entity)
    {
        const uint Tag = 0x7ACE5BAD;
        var data = entity.ReadBytes(1 << 20);
        for (int at = 0; at <= data.Length - 44; at += 4)
        {
            if (BitConverter.ToUInt32(data, at) != Tag || BitConverter.ToUInt32(data, at + 4) != 0 || data[at + 8] != 1) continue;
            float Real(int i) => BitConverter.ToSingle(data, at + 12 + 4 * i);
            if (Real(4) is not (> 0f and < 1000f) || Real(4) != MathF.Floor(Real(4)) || Real(5) != 0f || Real(6) != 0f || Real(7) != 0f) continue;
            for (int i = 0; i < 8; ++i) if (Real(i) != 0f) made.Numbers[$"SD_NUM_{i + 1}"] = Real(i);
            return;
        }
    }

    private GameEntry? HomeOf(GameEntry entry) => _assets.TryGet(entry.Path[..entry.Path.LastIndexOf('/')], out var pack) ? pack : null;

    private ScriptModule? Role(ScriptModule? owner, GameEntry pack, GameEntry script)
    {
        var key = (pack.Name, script.Name);
        if (_roles.TryGetValue(key, out var known) && !known.Gone) return known;
        string name = System.IO.Path.GetFileNameWithoutExtension(script.Name);
        var file = known?.File;
        try { file ??= new ScriptFile(name.ToUpperInvariant(), script.ReadBytes(1 << 22), _assets.Mount.HashNames, _library.Find); }
        catch (Exception e) when (e is System.IO.InvalidDataException or IndexOutOfRangeException or ArgumentException)
        {
            GD.PushWarning($"[Story] {name}: {e.Message}");
            return null;
        }
        var made = _machine.Load(file, owner?.Mission);
        made.Pack = pack;
        return _roles[key] = made;
    }

    private readonly Dictionary<string, PathGraph?> _ways = new(StringComparer.OrdinalIgnoreCase);

    private PathGraph? PathNamed(string name)
    {
        if (name == "") return null;
        if (_ways.TryGetValue(name, out var known)) return known;
        uint hash = GameAssets.Hash(name);
        try { known = _assets.Resources.FirstOrDefault(e => e.Type == 46 && e.Hash == hash) is { } entry ? new PathGraph(name, entry.ReadBytes(1 << 20), _assets.Mount.HashNames) : null; }
        catch (Exception e) when (e is System.IO.InvalidDataException or ArgumentException) { GD.PushWarning($"[Story] {name}: {e.Message}"); }
        if (known == null) GD.Print($"[Story] There is no path {name}.");
        return _ways[name] = known;
    }

    public Godot.Collections.Dictionary Paths()
    {
        var result = new Godot.Collections.Dictionary();
        foreach (var entry in _assets.Resources.Where(e => e.Type == 46).DistinctBy(e => e.Hash))
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(entry.Name);
            try
            {
                var path = new PathGraph(name, entry.ReadBytes(1 << 20), _assets.Mount.HashNames);
                result[name] = string.Join(' ', path.Nodes.Where(n => n.Call != "" || n.State != "" || n.Settings.Count > 0).Select(n => $"{n.Index}:{n.State}:{n.Call}:{string.Join(',', n.Settings.Select(s => $"{s.Key}={s.Value}"))}")) + $" [{path.Nodes.Count}]";
            }
            catch (Exception e) { result[name] = "! " + e.Message; }
        }
        return result;
    }

    private MindGraph? Graph(string name) => (_graphs ??= new MindGraphs(_assets)).Find(name);

    private void Run(StoryPerson person, string machine, bool push = false)
    {
        if (!push) person.Machines.Clear();
        person.Machines.Add(machine);
        Resume(person);
    }

    private void Resume(StoryPerson person)
    {
        var fight = person.Fight;
        string machine = person.Machine;
        if (fight.Mind is { } over)
        {
            over.Quit();
            (person.Before, fight.Mind) = (over, null);
        }
        if (machine.ToLowerInvariant() is not ("start_in_car" or "go_to_car")) Unseat(person);
        fight.Peaceful = false;
        fight.Flies = false;
        if (person.Person.State == Traffic.Step.OnFoot) person.Person.Brawl();
        fight.Reset();
        switch (machine.ToLowerInvariant())
        {
            case "" or "idle_base" or "lite_idle" or "slave" or "path_test_base":
                fight.Peaceful = true;
                break;
            case "start_in_car" or "go_to_car":
                fight.Peaceful = true;
                Seat(person);
                Arm(person);
                return;
            default:
                if (Graph(machine) is not { } graph)
                {
                    GD.Print($"[Story] There is no machine {machine}.");
                    fight.Peaceful = true;
                    break;
                }
                fight.Peaceful = machine.StartsWith("puppet", StringComparison.OrdinalIgnoreCase) || machine.StartsWith("ped_", StringComparison.OrdinalIgnoreCase) ||
                    machine.StartsWith("purse_", StringComparison.OrdinalIgnoreCase) || machine.StartsWith("beat_down", StringComparison.OrdinalIgnoreCase) ||
                    machine.StartsWith("civilian", StringComparison.OrdinalIgnoreCase) || machine.Equals("cower_only", StringComparison.OrdinalIgnoreCase) ||
                    machine.Equals("follow_layer", StringComparison.OrdinalIgnoreCase);
                Stands();
                if (_city.Life is { } life) fight.Mind = new Mind(fight, life, graph, person.Set, Graph, person.Before) { Way = PathNamed(person.PathGraph), WayStart = person.PathStart };
                return;
        }
        Stands();

        void Stands()
        {
            fight.Flies = fight.Moves.Has("Fly") && fight.Moves.State("RUN") == null && fight.Moves.State("Run_State") == null;
            if (!fight.Busy) fight.Wait();
        }
    }

    private void Hears(StoryPerson person, string signal)
    {
        if (signal.StartsWith("call:"))
        {
            string call = signal[5..] + "()";
            if (person.Owner is { Gone: false } own && _machine.Perform(own, call)) return;
            foreach (var module in _machine.Modules.ToArray()) if (_machine.Perform(module, call)) return;
            GD.Print($"[Story] No script has {call}.");
            return;
        }
        if (signal.StartsWith("raise:"))
        {
            _machine.Raise(signal[6..]);
            return;
        }
        if (signal.StartsWith("offer:") && signal.Split(':') is [_, var offered, var file, ..] offer)
        {
            if (InteractOf(person.Script, file) is { } interact && BoardOf(person) is var board && board[HashOf(offered)] == null)
                board.Interactions.Add(new Interaction
                {
                    Id = HashOf(offered), Kind = offer.Length > 3 ? Interaction.Rescue : Interaction.Generic, File = interact, Button = Interaction.Forced, Side = 3, Once = true, AnyWay = true
                });
            return;
        }
        if (signal.StartsWith("take:") && signal.Split(':') is [_, var whom, var grip])
        {
            if (FindEntity(whom) is { Valid: true } target && _boards.GetValueOrDefault(target) is { } hold && hold[HashOf(grip)] is { } what) Begin(person, hold, what, true);
            return;
        }
        if (signal == "release")
        {
            if (_plays.Find(p => p.Part == Part.Carrying && p.Doer == person) is { } carried) SetDown(carried);
            return;
        }
        Shaken(person, signal);
        if (signal == "AI_GET_OUT_OF_CAR_FINISHED") person.Person.Overlooked = false;
        if (signal == "DAMAGED" && _plays.Find(p => p.Doer == person && p.Part == Part.Straining) is { } play) Decide(play, false);
        _machine.Raise(signal is "AI_GET_IN_CAR_FINISHED" or "AI_GET_OUT_OF_CAR_FINISHED" or "going_to_steal_car" ? signal : "entity::" + signal, person);
    }

    private void Asks(StoryPerson person, string function, object[] with)
    {
        if (person.Own is not { } own) return;
        var kinds = new List<string>();
        var cells = new List<int>();
        foreach (object one in with)
            switch (one)
            {
                case float number:
                    kinds.Add("num");
                    cells.Add(BitConverter.SingleToInt32Bits(number));
                    break;
                case Vector3 place:
                    kinds.Add("vector3d");
                    for (int i = 0; i < 3; ++i) cells.Add(BitConverter.SingleToInt32Bits(place[i]));
                    break;
                case Stuff stuff:
                    kinds.Add("string_hash");
                    cells.Add((int)GameAssets.Hash(stuff.Name));
                    break;
                default:
                    kinds.Add("entity");
                    var thing = one switch
                    {
                        Named named => FindEntity(named.Name),
                        Ride ride => CarOf(ride) ?? new StoryCar { Name = "", File = "", Ride = ride, Life = person.Life },
                        _ => one as StoryEntity
                    };
                    cells.Add(thing == null ? 0 : _machine.IdOf(thing));
                    break;
            }
        _machine.Call(own, $"{function}({string.Join(',', kinds)})", [.. cells]);
    }

    private void Acts(StoryPerson person, Attack attack, float time, float dt, float lands)
    {
        if (_acts.TryGetValue(person, out var running))
        {
            if (time > 0f && running.Attack == attack)
            {
                _machine.Perform(running.Act, "frame_advance(num,num)", BitConverter.SingleToInt32Bits(dt), BitConverter.SingleToInt32Bits(lands));
                return;
            }
            _acts.Remove(person);
            _machine.Perform(running.Act, "deactivate()");
            _machine.Dismiss(running.Act);
            if (time < 0f) return;
        }
        if (time != 0f || person.Script is not { Gone: false } script || _machine.Make(script, attack.Script, _machine.IdOf(person)) is not { } made) return;
        _acts[person] = (attack, made);
        _machine.Perform(made, "activate()");
    }

    private void Harm(StoryEntity? entity, in Blow blow)
    {
        switch (entity)
        {
            case StoryHero { Player: { } hero }:
                hero.Suffer(blow with { Way = GameSpace.ToGodot(blow.Way) });
                break;
            case StoryPerson { Valid: true } person:
                person.Person.Hit(blow);
                break;
            case StoryCar { Valid: true } car:
                car.Suffer(blow);
                break;
            case StoryWard { Valid: true } thing:
                thing.Ward.Suffer(blow.Amount);
                break;
            case StoryPasser { Valid: true } passer:
                passer.Mark.Struck(blow with { Way = GameSpace.ToGodot(blow.Way) });
                break;
            case { Valid: true }:
                float left = entity.Number("HIT_POINTS");
                if (left > 0f) entity.SetNumber("HIT_POINTS", Math.Max(0f, left - blow.Amount));
                _machine.Raise("entity::DAMAGED", entity);
                if (left > 0f && left <= blow.Amount) _machine.Raise("entity::DESTROYED", entity);
                break;
        }
    }

    private void AddActors()
    {
        var add = _library.Add;
        void On(string name, Action<StoryEntity, ScriptCall> action) => add("entity." + name, c =>
        {
            if (c.Thing<StoryEntity>() is { Valid: true } entity) action(entity, c);
        });
        void One(string name, Action<StoryPerson, ScriptCall> action) => On(name, (e, c) =>
        {
            if (e is StoryPerson person) action(person, c);
        });
        void Ask(string name, Func<StoryEntity?, ScriptCall, float> answer) => add("entity." + name, c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.Return(answer(entity is { Valid: true } ? entity : null, c));
        });

        On("reset_ai()", (e, _) =>
        {
            if (e == _hero) Revive();
            else if (e is StoryPerson person && _entities.Contains(person)) Run(person, person.Person.Body.Moves.Machine);
        });
        void Change(string name, Action<StoryPerson, ScriptCall> action) => _library.Wait("entity." + name, c =>
        {
            if (c.Thing<StoryEntity>() is not StoryPerson { Valid: true } person) return true;
            if (c.First) return false;
            action(person, c);
            c.Return(1f);
            return true;
        });
        Change("change_ai_base_machine(str)", (p, c) => Run(p, c.Text()));
        Change("push_ai_base_machine(str)", (p, c) => Run(p, c.Text(), true));
        Change("pop_ai_base_machine()", (p, _) =>
        {
            if (p.Machines.Count > 1) p.Machines.RemoveAt(p.Machines.Count - 1);
            Resume(p);
        });
        add("entity.get_ai_base_machine_name()", c => c.Return((c.Thing<StoryEntity>() as StoryPerson)?.Machine ?? ""));
        On("suspend()", (e, _) => Suspend(e, true));
        On("unsuspend()", (e, _) => Suspend(e, false));
        One("set_immobile(num)", (p, c) => p.Fight.Braced = c.Flag());
        On("set_invulnerable(num)", (e, c) =>
        {
            bool on = c.Flag();
            if (e == _hero && _hero.Player is { } hero) hero.Health.Invulnerable = on;
            else if (e is StoryPerson person) person.Fight.Health.Invulnerable = on;
            else if (e is StoryCar car) car.Invulnerable = on;
        });
        On("set_time_dilation(num)", (e, c) =>
        {
            float pace = c.Number();
            if (e == _hero) _city.Pace(pace);
            else if (e is StoryPerson person) person.Person.Pace = pace;
        });
        On("set_velocity(vector3d)", (e, c) =>
        {
            var speed = c.Point();
            if (e == _hero && _hero.Player is { } hero) hero.Velocity = GameSpace.ToGodot(speed);
            else e.SetVector("VELOCITY", speed);
        });
        On("enable_collisions()", (e, _) => Firm(e, true));
        On("enable_collisions(num)", (e, c) => Firm(e, c.Flag()));
        On("disable_collisions()", (e, _) => Firm(e, false));
        foreach (string nothing in new[] { "set_physical(num)", "create_physical_interface()",
            "physical_ifc_manage_standing(num)" })
            add("entity." + nothing, _ => { });
        foreach (bool ignores in new[] { true, false })
            add($"entity.{(ignores ? "add" : "remove")}_collision_ignorance(entity)", c =>
            {
                StoryEntity? who = c.Thing<StoryEntity>(), what = c.Thing<StoryEntity>();
                if (who is not { Valid: true } || what is not { Valid: true }) return;
                if (who is not StoryPerson && what is StoryPerson) (who, what) = (what, who);
                if (who is StoryPerson { Person: var person })
                {
                    object? other = what == _hero ? Traffic.CarPerson.Hero : (what as StoryPerson)?.Person;
                    if (other != null)
                    {
                        if (ignores) person.Ignores.Add(other);
                        else person.Ignores.Remove(other);
                        return;
                    }
                    foreach (var body in Bodies(what.Body!))
                        if (ignores) person.Through.Add(body.GetRid());
                        else person.Through.Remove(body.GetRid());
                }
                else if ((who == _hero ? what : what == _hero ? who : null)?.Body is { } thing && _hero.Player is { } hero)
                    foreach (var body in Bodies(thing))
                        if (ignores) hero.AddCollisionExceptionWith(body);
                        else hero.RemoveCollisionExceptionWith(body);
            });

        static IEnumerable<CollisionObject3D> Bodies(Node node)
        {
            if (node is CollisionObject3D body) yield return body;
            foreach (var child in node.GetChildren())
                foreach (var found in Bodies(child)) yield return found;
        }
        add("enable_physics(num)", c => Stopped = !c.Flag());
        add("enable_ai(num)", c =>
        {
            bool on = c.Flag();
            foreach (var person in People) person.Fight.Asleep = !on;
        });

        foreach (var (kind, read) in new (string, Func<ScriptCall, object>)[] { ("float", c => c.Number()), ("int", c => (float)c.Whole()), ("str", c => c.Text()), ("hash", c => c.Text()),
            ("vector3d", c => c.Point()), ("entity", c => c.Thing<StoryEntity>() ?? new object()) })
        {
            string type = kind is "float" or "int" ? "num" : kind is "hash" ? "str" : kind;
            if (_library.Has($"entity.set_ai_param_{kind}(str,{type})")) On($"set_ai_param_{kind}(str,{type})", (e, c) =>
            {
                string name = c.Text();
                Tell(e, "", name, read(c));
            });
            if (_library.Has($"entity.set_inode_param_{kind}(str,str,{type})")) On($"set_inode_param_{kind}(str,str,{type})", (e, c) =>
            {
                string part = c.Text(), name = c.Text();
                Tell(e, part, name, read(c));
            });
        }
        foreach (string kind in new[] { "float", "int" })
        {
            Ask($"get_ai_param_{kind}(str)", (e, c) => Told(e, c.Text()));
            Ask($"get_inode_param_{kind}(str,str)", (e, c) =>
            {
                string part = c.Text();
                return Told(e, Mind.Of(part, c.Text()));
            });
        }
        One("set_path_graph(str)", (p, c) =>
        {
            p.PathGraph = c.Text();
            if (p.Fight.Mind is { } mind) mind.Way = PathNamed(p.PathGraph);
        });
        One("set_path_graph_start_node(num)", (p, c) =>
        {
            p.PathStart = c.Whole();
            if (p.Fight.Mind is { } mind) mind.WayStart = p.PathStart;
        });
        On("inhibit_universal_soldier_ability(str,num)", (_, _) => { });

        On("set_scripted_target(entity)", (e, c) =>
        {
            var target = c.Thing<StoryEntity>();
            if (e == _hero)
            {
                Watched = target;
                _city.Life?.Fix((target as StoryPerson)?.Person);
            }
            else if (e is StoryPerson person) person.Person.Quarry = target == _hero ? CarPerson.Hero : (target as StoryPerson)?.Person;
        });
        On("add_selectable_target(entity)", (e, c) =>
        {
            if (c.Thing<StoryEntity>() is not { Valid: true } target) return;
            if (target is StoryPerson person) person.Person.Overlooked = false;
            if (e == _hero && !_selectable.Contains(target)) _selectable.Add(target);
        });
        On("remove_selectable_target(entity)", (e, c) =>
        {
            if (c.Thing<StoryEntity>() is not { } target) return;
            if (target is StoryPerson person) person.Person.Overlooked = true;
            _selectable.Remove(target);
        });
        One("disable_as_target()", (p, _) => p.Person.Overlooked = true);
        On("set_special_target(num)", (_, _) => { });
        add("entity.get_last_attacker()", c =>
        {
            var entity = c.Thing<StoryEntity>();
            c.ReturnThing(entity == _hero ? People.FirstOrDefault(p => p.Person == _city.Life?.LastAttacker) : _hero);
        });
        add("entity.get_carry_slave()", c =>
        {
            var held = _city.Life?.Carried;
            c.ReturnThing(c.Thing() == _hero && held != null ? People.FirstOrDefault(p => p.Person == held) : null);
        });

        On("apply_damage(num)", (e, c) => Harm(e, new Blow(c.Number(), Combat.Harm.Plain, Vector3.Zero)));
        On("apply_directed_damage_cat(num,vector3d,str,num)", (e, c) =>
        {
            float amount = c.Number();
            var way = c.Point();
            Harm(e, new Blow(amount, Combat.Harm.Directed, way, c.Text()));
        });
        On("apply_explosive_damage(num,vector3d)", (e, c) =>
        {
            float amount = c.Number();
            Harm(e, new Blow(amount, Combat.Harm.Blast, e.Place - c.Point(), "Wounded_Explosive"));
        });
        On("apply_subdue(num)", (e, c) =>
        {
            float amount = c.Number();
            if (e is StoryPerson person && (person.Fight.Beaten || amount >= person.Fight.Health.Points)) person.Fight.Subdue();
        });
        On("poison(num,num)", (e, c) =>
        {
            float amount = c.Number(), time = c.Number();
            _poisons.Add((e, amount / Math.Max(time, 0.1f), time));
        });
        add("apply_radius_damage(vector3d,num,num,num,num)", c =>
        {
            var at = c.Point();
            float radius = c.Number(), amount = c.Number();
            _city.Life?.Blast(at, radius, amount, 0f, c.Flag(), c.Flag());
        });
        add("apply_donut_damage(vector3d,num,num,num,num,num)", c =>
        {
            var at = c.Point();
            float inner = c.Number(), outer = c.Number(), amount = c.Number();
            _city.Life?.Blast(at, outer, amount, inner, c.Flag(), c.Flag());
        });
        add("apply_radius_subdue(vector3d,num,num,num,num)", c =>
        {
            var at = c.Point();
            float radius = c.Number();
            foreach (var person in People.Where(p => p.Place.DistanceTo(at) <= radius && p.Fight.Beaten).ToArray()) person.Fight.Subdue();
        });

        Ask("physical_ifc_is_biped_physics_running()", (e, _) => e is StoryPerson { Fight.Falling: not null } || e == _hero && _hero.Player?.Limp == true ? 1f : 0f);
        On("physical_ifc_stop_biped_physics()", (_, _) => { });
        On("physical_ifc_cancel_all_velocity()", (e, _) =>
        {
            if (e == _hero && _hero.Player is { } hero) hero.Velocity = Vector3.Zero;
            if (_flights.TryGetValue(e, out var flight)) (flight.Body.LinearVelocity, flight.Body.AngularVelocity) = (Vector3.Zero, Vector3.Zero);
        });
        On("physical_ifc_apply_force(vector3d,num)", (e, c) =>
        {
            var force = c.Point();
            float mass = Math.Max(1f, c.Number());
            if (e == _hero && _hero.Player is { } hero) hero.Velocity += GameSpace.ToGodot(force) / mass;
            else if (_flights.TryGetValue(e, out var flight)) flight.Body.LinearVelocity += GameSpace.ToGodot(force) / mass;
            else if (e is not (StoryCar or StoryPerson)) Fly(e, force / mass, Vector3.Zero, 1f);
        });
        On("physical_ifc_start_prop_physics(vector3d,num)", (e, c) =>
        {
            var speed = c.Point();
            Start(e, speed, 1f, c.Number());
        });
        On("physical_ifc_stop_prop_physics()", (e, _) => Land(e));
        Ask("physical_ifc_is_prop_physics_running()", (e, _) => Flies(e) ? 1f : 0f);
        Ask("physical_ifc_is_prop_physics_at_rest()", (e, _) => Flies(e) ? 0f : 1f);
        On("physical_ifc_set_pendulum(entity,num)", (e, c) =>
        {
            if (c.Thing<StoryEntity>() is { } from) _swings[e] = (from, null, c.Number());
        });
        On("physical_ifc_set_pendulum(vector3d,num)", (e, c) =>
        {
            var from = c.Point();
            _swings[e] = (null, from, c.Number());
        });
        On("physical_ifc_clear_pendulum()", (e, _) => _swings.Remove(e));
        One("setup_tether(vector3d,num)", (p, c) => p.Fight.Leash = (c.Point(), c.Number()));
        One("cancel_tether()", (p, _) => p.Fight.Leash = null);
        On("set_throwable(num)", (e, c) => e.Rooted = !c.Flag());
        Ask("is_throwable()", (e, _) => e is { Rooted: false } && e.Handle(_assets) != null ? 1f : 0f);
        AddCars();
    }

    private void Start(StoryEntity thing, Vector3 speed, float gravity, float stray)
    {
        if (thing is StoryCar car)
        {
            car.Throw(speed, gravity, stray);
            return;
        }
        if (thing is StoryPerson person)
        {
            person.Person.Hit(new Blow(0f, Combat.Harm.Blast, speed, "Enter_Prop_Physics"));
            return;
        }
        if (thing == _hero) return;
        Fly(thing, speed + Shaken(), Shaken(), gravity);
        _machine.Raise("entity::PROP_PHYSICS_START", thing);

        Vector3 Shaken() => new Vector3(_random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f) * 2f * stray;
    }

    internal List<Vector3> Selectable()
    {
        _selectable.RemoveAll(t => !t.Valid);
        return [.. _selectable.Select(t => GameSpace.ToGodot(t.Place))];
    }

    public int Chosen() => Selectable().Count;
    private readonly List<StoryEntity> _selectable = [];
    private readonly List<(StoryEntity Who, float Rate, float Left)> _poisons = [];
    private readonly Dictionary<StoryEntity, (StoryEntity? From, Vector3? At, float Length)> _swings = [];

    internal void Suspend(StoryEntity entity, bool on)
    {
        if (entity == _hero && _hero.Player is { } hero) hero.Frozen = on;
        else if (entity is StoryPerson person) person.Fight.Asleep = on;
        else if (entity is StoryCar car) car.Asleep = on;
    }

    private void Tell(StoryEntity entity, string part, string name, object value)
    {
        if (entity == _hero)
        {
            _hero.Player?.Tuning.Set(name, value as float? ?? 0f);
            return;
        }
        if (entity is StoryCar car)
        {
            car.Tell(name, value);
            return;
        }
        if (entity is not StoryPerson person) return;
        person.Set[Mind.Of(part, name)] = value is StoryPerson other ? other.Fight : value;
        float number = value as float? ?? 0f;
        switch (name.ToLowerInvariant())
        {
            case "switch_state" when value is string state:
                person.Fight.Mind?.Request(state);
                break;
            case "hit_react_enabled": person.Fight.Steady = number == 0f; break;
            case "enabled" when part.Equals("std_default_trans_inode", StringComparison.OrdinalIgnoreCase): person.Fight.Aloof = number == 0f; break;
            case "team" when value is string team: person.Fight.Team = team; break;
            case "get_out_now": person.Person.WantsOut = number != 0f; break;
            case "assigned_car" or "assigned_seat" when person.Machine is "start_in_car" or "go_to_car":
                Seat(person);
                Arm(person);
                break;
        }
    }

    private float Told(StoryEntity? entity, string name)
    {
        if (entity == null) return 0f;
        if (entity == _hero) return _hero.Player?.Tuning.Get(name) ?? 0f;
        if (entity is not StoryPerson person) return entity.Number(name);
        return person.Set.GetValueOrDefault(name) as float? ?? person.Fight.Moves.Number(name, 0f);
    }

    private void Act(float step)
    {
        foreach (var person in People) person.Follow();
        Accompany();
        for (int i = _poisons.Count - 1; i >= 0; --i)
        {
            var (who, rate, left) = _poisons[i];
            if (!who.Valid || left <= 0f)
            {
                _poisons.RemoveAt(i);
                continue;
            }
            who.SetNumber("HIT_POINTS", Math.Max(1f, who.Number("HIT_POINTS") - rate * step));
            _poisons[i] = (who, rate, left - step);
        }
        AdvanceFlights(step);
        AdvanceHeaps(step);
    }
}
