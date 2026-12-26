using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const float SlideTime = 0.5f, Ramp = 0.25f;

    private enum Part { Sliding, Grabbing, Straining, Acting, Ending, Carrying, SettingDown, Over }

    private abstract class Side
    {
        public Transform3D From, At;
        protected float Length, Time;
        public abstract bool Take(uint clip, bool loop = false);
        public abstract void Show(float dt);
        public abstract void Heave(uint up, uint down, float share, bool falling);
        public virtual void Free() { }
        public bool Over => Time >= Length - 0.0001f;
        public void Rest() => (Time, Length) = (0f, 0f);
        protected float Next(float dt) => Time = MathF.Min(Time + dt, Length);
    }

    private sealed class HeroSide(SpiderMan hero) : Side
    {
        private string _clip = "idle";
        private RootPath? _path;
        private bool _fresh;

        public override bool Take(uint clip, bool loop = false)
        {
            From = At;
            Rest();
            if (clip == 0 || hero.ClipOf(clip) is not { } name) return false;
            (_clip, _path, _fresh) = (name, hero.Motion.Path(name), true);
            Length = hero.Motion.Duration(name);
            return true;
        }

        public override void Show(float dt)
        {
            float moment = Next(dt);
            if (_path != null && Length > 0f) At = From * _path.Frame(moment);
            hero.Lead(GameSpace.ToGodot(At), _clip, dt, null, _fresh);
            _fresh = false;
        }

        public override void Heave(uint up, uint down, float share, bool falling)
        {
            string? rise = hero.ClipOf(up), sink = down == 0 ? null : hero.ClipOf(down);
            string? clip = falling && sink != null ? sink : rise;
            if (clip == null) return;
            float moment = (clip == rise ? share : 1f - share) * hero.Motion.Duration(clip);
            At = From;
            if (rise != null && clip != rise && hero.Motion.Path(rise) is { } way) At *= way.Frame(hero.Motion.Duration(rise));
            if (hero.Motion.Path(clip) is { } path) At *= path.Frame(moment);
            hero.Lead(GameSpace.ToGodot(At), clip, 0f, moment);
        }

        public override void Free() => hero.Unlead();
    }

    private sealed class PersonSide(Story story, StoryPerson person) : Side
    {
        private Move? _move;
        private bool _loop, _fresh, _led;
        private bool Beaten => _led && person.Fight is { Stance: not Stance.Led, Health.Gone: true };

        public override bool Take(uint clip, bool loop = false)
        {
            From = At;
            Rest();
            var body = person.Person.Body;
            if (clip == 0 || body.Moves.Clip(clip, story._assets, body.Model) is not { } move) return false;
            (_move, _loop, _fresh, Length) = (move, loop, true, move.Once);
            return true;
        }

        public override void Show(float dt)
        {
            float moment = Next(dt);
            if (Beaten) return;
            if (_move?.Path is { } path && !_loop && Length > 0f) At = From * path.Frame(moment);
            person.Fight.Lead(At, _fresh ? _move : null, _loop);
            person.Person.Body.Show(person.Person);
            (_fresh, _led) = (false, true);
        }

        public override void Heave(uint up, uint down, float share, bool falling)
        {
            if (Beaten) return;
            Move? Of(uint clip) => clip == 0 ? null : person.Person.Body.Moves.Clip(clip, story._assets, person.Person.Body.Model);
            Move? rise = Of(up), sink = Of(down), move = falling && sink != null ? sink : rise;
            if (move == null) return;
            float moment = (move == rise ? share : 1f - share) * move.Once;
            At = From;
            if (rise?.Path is { } way && move != rise) At *= way.Frame(rise.Once);
            if (move.Path is { } path) At *= path.Frame(moment);
            person.Fight.Lead(At, person.Fight.Move == move ? null : move, false, moment);
            person.Person.Body.Show(person.Person);
        }

        public bool Approaches(Vector3 goal, uint clip, float dt)
        {
            var way = (goal - At.Origin).Slide(Vector3.Up);
            if (way.Length() < 1.5f) return false;
            var moves = person.Person.Body.Moves;
            var run = (clip == 0 ? null : moves.Clip(clip, story._assets, person.Person.Body.Model)) ?? moves.State("RUN") ?? moves.State("Walk");
            float pace = run?.Pace is > 0.5f and var known ? known : 5f;
            var next = At.Origin + way.Normalized() * MathF.Min(pace * dt, way.Length());
            if (person.Life.Footing(next) is { } ground && MathF.Abs(ground + person.Fight.Stature - next.Y) < 2f) next.Y = ground + person.Fight.Stature;
            At = From = new Transform3D(StoryEntity.Facing(way.Normalized()), next);
            if (Beaten) return false;
            person.Fight.Lead(At, person.Fight.Move == run ? null : run, true);
            person.Person.Body.Show(person.Person);
            _led = true;
            return true;
        }

        public override void Free()
        {
            if (Beaten) return;
            if (_move is { Path: null } move && !_loop) person.Fight.LetGo(At * person.Fight.Moves.Carries(move));
            else person.Fight.LetGo();
        }
    }

    private sealed class ThingSide(Story story, StoryEntity thing) : Side
    {
        private PathClip? _clip;
        private JointClip? _joints;

        public override bool Take(uint clip, bool loop = false)
        {
            From = At;
            Rest();
            _clip = clip == 0 ? null : story.PathOf(clip);
            _joints = clip == 0 || _clip != null ? null : story.JointsOf(thing, clip);
            Length = _clip?.Length ?? _joints?.Length ?? 0f;
            return _clip != null || _joints != null;
        }

        public override void Show(float dt)
        {
            float moment = Next(dt);
            if (_clip != null) At = From * _clip.At(moment);
            thing.Pose = At;
            Bend(_joints, moment);
        }

        private void Bend(JointClip? clip, float moment)
        {
            if (clip == null || thing.Body is not { } body) return;
            foreach (var piece in body.GetChildren().OfType<MeshInstance3D>())
                if (piece.HasMeta(GameAssets.BoneKey)) piece.Transform = GameSpace.ToGodot(clip.At(piece.GetMeta(GameAssets.BoneKey).AsInt32(), moment));
        }

        public override void Heave(uint up, uint down, float share, bool falling)
        {
            PathClip? rise = story.PathOf(up), sink = down == 0 ? null : story.PathOf(down);
            At = From;
            if (rise != null) At *= falling && sink != null ? rise.At(rise.Length) * sink.At((1f - share) * sink.Length) : rise.At(share * rise.Length);
            thing.Pose = At;
            if (rise != null || story.JointsOf(thing, up) is not { } opens) return;
            var closes = falling && down != 0 ? story.JointsOf(thing, down) : null;
            Bend(closes ?? opens, closes != null ? (1f - share) * closes.Length : share * opens.Length);
        }
    }

    private sealed class Interplay
    {
        public required Interactable Board { get; init; }
        public required Interaction What { get; init; }
        public required StoryEntity Doer { get; init; }
        public required Side One { get; init; }
        public required Side Other { get; init; }
        public StoryEntity Target => Board.Owner;
        public InteractFile File => What.File;
        public Part Part;
        public Transform3D Start, Goal, Original, Hung;
        public float Time, Arrow, Score;
        public int Zone;
        public bool Won, Falling, Forced;
        public StorySound? Noise;
        public bool Busy => Part is not (Part.Carrying or Part.Over);
    }

    private readonly Dictionary<StoryEntity, Interactable> _boards = [];
    private readonly List<Interplay> _plays = [];
    private Dictionary<uint, PathClip>? _paths;
    private readonly HashSet<string> _pathPacks = [];

    internal (float Arrow, float Centre, float Green, float Edge, float Age)? Meter
    {
        get
        {
            if (_hero.Player?.Effort is { } effort) return (effort, 1f, 0.3f, 0.6f, 1f);
            if (_plays.Find(p => p.Part == Part.Straining && p.Doer == _hero) is not { } play) return null;
            if (play.File.Zones.Length == 0) return (play.Arrow, 1f, 0.3f, 0.6f, play.Time);
            var zone = play.File.Zones[play.Zone];
            return (play.Arrow, zone.Centre, zone.Width * 0.5f, (zone.Width + zone.Edge) * 0.5f, play.Time);
        }
    }

    private StoryEntity? Burden => _plays.Find(p => p.Part is Part.Carrying or Part.SettingDown && p.Doer == _hero)?.Target;

    private readonly Dictionary<uint, Dictionary<uint, JointClip?>> _joints = [];

    private JointClip? JointsOf(StoryEntity thing, uint clip)
    {
        if (thing.Body is not { } body) return null;
        uint model = GameAssets.Hash(body.HasMeta(GameAssets.ModelKey) ? body.GetMeta(GameAssets.ModelKey).AsString() : thing.File[(thing.File.LastIndexOfAny(['\\', '/']) + 1)..]);
        if (!_joints.TryGetValue(model, out var known)) _joints[model] = known = [];
        if (known.TryGetValue(clip, out var found)) return found;
        if (_assets.Resources.FirstOrDefault(e => e.Type == 2 && e.Hash == model) is not { } bones) return known[clip] = null;
        byte[] rig = bones.ReadBytes(1 << 16), name = BitConverter.GetBytes(clip);
        foreach (string pack in Holders())
            foreach (var bank in Pack(pack)?.Children.Where(e => e.Type == 1) ?? [])
                if (bank.ReadBytes(32 << 20) is var data && data.AsSpan().IndexOf(name) >= 0)
                    foreach (var (hash, joints) in JointClip.Read(_assets, data, rig)) known.TryAdd(hash, joints);
        return known[clip] = known.GetValueOrDefault(clip);
    }

    private string[] Holders() => [.. _packs.Concat(_machine.Modules.Select(m => m.Mission as Mission).OfType<Mission>().Select(m => "PK_" + m.Script.ToUpperInvariant())).Distinct()];

    private PathClip? PathOf(uint clip)
    {
        _paths ??= [];
        if (_paths.TryGetValue(clip, out var known)) return known;
        foreach (string name in Holders())
        {
            if (!_pathPacks.Add(name) || Pack(name) is not { } pack) continue;
            foreach (var (hash, path) in PathClip.Read(_assets, pack)) _paths.TryAdd(hash, path);
        }
        return _paths.GetValueOrDefault(clip);
    }

    private InteractFile? InteractOf(ScriptModule? owner, string path)
    {
        string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        if (name.LastIndexOf('.') is var dot and > 0) name = name[..dot];
        uint hash = GameAssets.Hash(name);
        var home = (owner?.Mission as Mission is { } mission ? Pack("PK_" + mission.Script) : null) ?? Pack(Arena)!;
        var entry = _assets.Find(Inside(home), 58, hash) ?? _assets.Resources.FirstOrDefault(e => e.Type == 58 && e.Hash == hash);
        if (entry == null)
        {
            if (_absent.Add(name)) GD.Print($"[Story] There is no {path}.");
            return null;
        }
        return new InteractFile(entry.ReadBytes(1 << 16));
    }

    private void AddInteractions()
    {
        var add = _library.Add;
        add("entity.create_interactable_ifc()", c => c.ReturnThing(c.Thing<StoryEntity>() is { Valid: true } entity ? BoardOf(entity) : null));
        add("entity.get_interactable_ifc()", c => c.ReturnThing(c.Thing<StoryEntity>() is { Valid: true } entity ? BoardOf(entity) : null));
        add("entity.get_carry_slave()", c =>
        {
            var who = c.Thing<StoryEntity>();
            c.ReturnThing(_plays.Find(p => p.Doer == who && p.Part is Part.Carrying or Part.SettingDown)?.Target);
        });
        add("entity.add_exclusive_interactor(string_hash,interactable_interface)", c =>
        {
            var who = c.Thing<StoryEntity>();
            int id = c.Raw();
            if (who != null && c.Thing<Interactable>()?[id] is { } what) what.Only.Add(who);
        });
        add("entity.force_activate_interaction(string_hash,interactable_interface)", c =>
        {
            var who = c.Thing<StoryEntity>();
            int id = c.Raw();
            if (who is { Valid: true } && c.Thing<Interactable>() is { } board && board[id] is { } what) Begin(who, board, what, true);
        });

        void On(string name, Action<Interaction, ScriptCall> action) => add("interactable_interface." + name, c =>
        {
            var board = c.Thing<Interactable>();
            int id = c.Raw();
            if (board?[id] is { } what) action(what, c);
        });
        add("interactable_interface.create_interaction(string_hash,num,str)", c =>
        {
            var board = c.Thing<Interactable>();
            int id = c.Raw(), kind = c.Whole();
            string path = c.Text();
            if (board == null || InteractOf(c.Thread.Instance.Module, path) is not { } file) return;
            var what = new Interaction { Id = id, Kind = kind, File = file };
            if (board.Owner is StoryCar { Valid: true } car && kind == Interaction.Attach)
            {
                what.Deck = car.Ride.Combat ??= new Traffic.CarCombat { Enabled = false };
                (what.Deck.Open, what.Deck.Reach) = (true, at => what is { Enabled: true, Button: Interaction.Itself } && what.Reaches(car, at));
            }
            board.Interactions.RemoveAll(i => i.Id == id);
            board.Interactions.Add(what);
        });
        On("add_point_trigger(string_hash,num,vector3d,num)", (what, c) => what.Spots.Add((c.Flag(), c.Point(), Vector3.Zero, c.Number())));
        On("add_box_trigger(string_hash,num,vector3d,vector3d)", (what, c) => what.Spots.Add((c.Flag(), c.Point(), c.Point(), 0f)));
        On("enable_interaction(string_hash)", (what, _) =>
        {
            what.Enabled = true;
            if (what.Deck is { } deck) deck.Open = true;
        });
        On("disable_interaction(string_hash)", (what, _) =>
        {
            what.Enabled = false;
            if (what.Deck is { } deck) deck.Open = false;
        });
        On("one_shot(string_hash)", (what, _) => what.Once = true);
        On("nondirectional(string_hash)", (what, _) => what.AnyWay = true);
        On("set_activation_button(string_hash,num)", (what, c) => what.Button = c.Whole());
        On("set_approach(string_hash,num)", (what, c) => what.Side = c.Whole());

        AddChild(new Later(Bear) { Name = "Later", ProcessPhysicsPriority = 5 });
        _machine.Raised += (name, source) =>
        {
            if (source is not StoryEntity target) return;
            if (target is StoryPerson { Valid: true, Fight.Mind: { } mind })
            {
                string told = name[(name.LastIndexOf(':') + 1)..];
                if (!name.StartsWith("entity::", StringComparison.OrdinalIgnoreCase)) mind.Mark(told);
                mind.Signal(told);
            }
            bool lost = name.Equals("entity::FORCE_INTERACTION_FAILURE", StringComparison.OrdinalIgnoreCase);
            if (!lost && !name.Equals("entity::FORCE_INTERACTION_SUCCESS", StringComparison.OrdinalIgnoreCase)) return;
            if (_plays.Find(p => p.Target == target && p.Busy) is { } play) Decide(play, !lost);
        };
    }

    private Interactable BoardOf(StoryEntity entity)
    {
        if (!_boards.TryGetValue(entity, out var board)) _boards[entity] = board = new Interactable(entity);
        return board;
    }

    private (Interactable Board, Interaction What)? Chance(params int[] buttons)
    {
        if (!_hero.Valid || _hero.Player is not { MayUse: true } hero) return null;
        var here = _hero.Place;
        (Interactable, Interaction)? best = null;
        float nearest = float.MaxValue;
        foreach (var (owner, board) in _boards)
        {
            if (!owner.Valid || owner.Place.DistanceSquaredTo(here) is var gap && gap >= nearest || _plays.Exists(p => p.Target == owner)) continue;
            foreach (var what in board.Interactions)
            {
                if (!what.Enabled || what.Deck != null || !buttons.Contains(what.Button) || what.Only.Count > 0 && !what.Only.Contains(_hero) || !what.Reaches(owner, here)) continue;
                if (!what.AnyWay && _hero.Forward.Slide(Vector3.Up).Dot((owner.Place - here).Slide(Vector3.Up)) < 0f) continue;
                (best, nearest) = ((board, what), owner.Place.DistanceSquaredTo(here));
                break;
            }
        }
        return best;
    }

    private bool UseSomething()
    {
        if (!Playing || _hero.Player is not { } hero) return false;
        if (_plays.Find(p => p.Part == Part.Carrying && p.Doer == _hero) is { } burden)
        {
            if (hero.MaySetDown && hero.Tuning.Get("safe_to_put_down", 1f) != 0f) SetDown(burden);
            return true;
        }
        if (Chance(Interaction.Pressed) is not { } chance) return false;
        Begin(_hero, chance.Board, chance.What);
        return true;
    }

    public bool UseHere() => UseSomething();
    public Vector3[] Chances() => [.. _boards.Where(b => b.Key.Valid).SelectMany(b => b.Value.Interactions
        .Where(i => i.Enabled && i.Button is Interaction.Pressed or Interaction.Held && i.Spots.Count > 0 && (i.Only.Count == 0 || i.Only.Contains(_hero)))
        .Select(i => GameSpace.ToGodot(i.Spots[0].Relative ? b.Key.Pose * i.Spots[0].Centre : i.Spots[0].Centre)))];
    public string Doing() => _plays.Find(p => p.Doer == _hero)?.Part.ToString() ?? "";

    public string Bound() => _hero.Player is not { } hero ? "gone" : string.Join(' ', new[] { SpiderMan.Deaf ? "deaf" : "", hero.Frozen ? "frozen" : "", _held ? "held" : "", _stopped ? "stopped" : "",
        hero.RaceLocked ? "locked" : "", hero.Tuning.Flag("loco_allow_walk_run", true) ? "" : "forbidden" }.Where(w => w != ""));

    public void Unbind()
    {
        foreach (string what in new[] { "walk_run", "jump", "crawl", "bounce", "grab", "punch", "kick", "web_tie", "web_splat", "web_zip", "swing" }) _hero.Player?.Tuning.Set("loco_allow_" + what, 1f);
    }

    public float Gap() => Meter is { } meter ? meter.Centre - meter.Arrow : 0f;

    private Side? SideOf(StoryEntity who) => who switch
    {
        StoryHero { Player: { } hero } => new HeroSide(hero),
        StoryPerson person => new PersonSide(this, person),
        { Valid: true } => new ThingSide(this, who),
        _ => null
    };

    private void Begin(StoryEntity doer, Interactable board, Interaction what, bool forced = false)
    {
        var target = board.Owner;
        if (!target.Valid || !what.Enabled || _plays.Exists(p => p.Busy && (p.Doer == doer || p.Target == target || p.Target == doer))) return;
        if (what.Kind == Interaction.Attach)
        {
            if (doer == _hero && target is StoryPerson beast) Climb(beast, what);
            return;
        }
        if (SideOf(doer) is not { } one || SideOf(target) is not { } other) return;
        var play = new Interplay { Board = board, What = what, Doer = doer, One = one, Other = other, Forced = forced };
        play.Original = other.From = other.At = target.Pose;
        play.Start = one.From = one.At = doer.Pose;
        var spot = what.File.Spot ?? Transform3D.Identity;
        if (what.Side == 1)
        {
            var way = target.Pose.Basis.Transposed() * (doer.Place - target.Place).Slide(Vector3.Up);
            float turn = MathF.Atan2(way.X, way.Z) - MathF.Atan2(spot.Origin.X, spot.Origin.Z);
            spot = new Transform3D(new Basis(Vector3.Up, turn), Vector3.Zero) * spot;
        }
        play.Goal = what.File.Spot == null ? doer.Pose : target.Pose * spot;
        if (doer == _hero) _hero.Player!.Follow();
        _plays.Add(play);
        _machine.Raise("entity::INTERACTION_PRE_ANIMS_PHASE", target);
    }

    private void Interact(float step)
    {
        if (_hero.Player is { } hero) hero.Use ??= UseSomething;
        HoldOn();
        if (Chance(Interaction.Itself) is { } itself) Begin(_hero, itself.Board, itself.What);
        else if (_hero.Player?.KeepsHold == true && Chance(Interaction.Held) is { } held) Begin(_hero, held.Board, held.What);
        foreach (var play in _plays.ToArray())
        {
            if (!play.Target.Valid || !play.Doer.Valid || play.Doer == _hero && _hero.Player is { } him && (him.Down || him.Stricken && play.Busy))
            {
                Abandon(play);
                continue;
            }
            if (play.Busy) Go(play, step);
        }
        _plays.RemoveAll(p => p.Part == Part.Over);
        foreach (var gone in _boards.Keys.Where(k => k.Gone).ToArray()) _boards.Remove(gone);
    }

    private void Go(Interplay play, float step)
    {
        play.Time += step;
        switch (play.Part)
        {
            case Part.Sliding:
                if (play.One is PersonSide runner && play.What.Side != 3 && runner.Approaches(play.Goal.Origin, play.File[InteractFile.Approach].Own, step))
                {
                    (play.Start, play.Time) = (play.One.At, 0f);
                    return;
                }
                float share = play.What.Side == 3 ? 1f : Math.Clamp(play.Time / SlideTime, 0f, 1f);
                play.One.At = play.Start.InterpolateWith(play.Goal, share);
                play.One.Show(step);
                if (share < 1f) return;
                _machine.Raise("entity::INTERACTION_PRE_INTERACT_PHASE", play.Target);
                if (play.Part != Part.Sliding) return;
                if (play.File.Has(InteractFile.Grab)) Enter(play, Part.Grabbing, InteractFile.Grab);
                else Act(play);
                return;
            case Part.Grabbing:
                if (Both(play, step)) Act(play);
                return;
            case Part.Straining:
                Strain(play, step);
                return;
            case Part.Acting:
                if (!Both(play, step)) return;
                if (play.What.Kind == Interaction.Rescue) Carry(play);
                else Decide(play, true);
                return;
            case Part.Ending:
                if (Both(play, step)) Finish(play);
                return;
            case Part.SettingDown:
                play.One.Show(step);
                if (play.Doer.HoldsAt is { } hand) play.Other.At = hand;
                play.Other.Show(step);
                if (!play.One.Over || !play.Other.Over) return;
                _hero.Player?.Shoulder(false);
                _machine.Raise("entity::INTERACTION_POST_INTERACT_PHASE", play.Target);
                Leave(play);
                _machine.Raise("entity::PUT_DOWN", play.Target);
                return;
        }
    }

    private static bool Both(Interplay play, float step)
    {
        play.One.Show(step);
        play.Other.Show(step);
        return play.One.Over && play.Other.Over;
    }

    private static void Enter(Interplay play, Part part, int set, bool loop = false)
    {
        (play.Part, play.Time) = (part, 0f);
        var (own, other) = play.File[set];
        play.One.Take(own, loop);
        play.Other.Take(other, loop);
    }

    private void Act(Interplay play)
    {
        play.Part = Part.Acting;
        _machine.Raise("entity::INTERACTION_INTERACT_PHASE", play.Target);
        if (play.Part != Part.Acting) return;
        Enter(play, play.File.Strength ? Part.Straining : Part.Acting, InteractFile.Act);
        if (play.Part != Part.Straining) return;
        (play.Arrow, play.Score, play.Zone, play.Falling) = (0f, 0f, 0, false);
        if (play.Doer == _hero) _hero.Player?.Strain(true);
        if (play.File.Strain != 0 && _assets.Mount.HashNames.TryGetValue(play.File.Strain, out var noise))
        {
            play.Noise = Sound(noise, null);
            play.Noise.Entity = play.Target;
            Start(play.Noise, 0f);
        }
    }

    private void Strain(Interplay play, float step)
    {
        var zones = play.File.Zones;
        float before = play.Arrow;
        float pull = play.Doer == _hero ? _hero.Player!.Strain() : (0.2f + 0.2f * MathF.Sin(3f * play.Time)) * step;
        if (play.Time <= Ramp)
        {
            play.Arrow = play.Time;
            if (zones.Length > 0) play.Score = zones[0].Start * play.Time / Ramp;
        }
        else
        {
            play.Arrow = Math.Clamp(play.Arrow + pull - 0.1f * play.File.Difficulty * step, 0f, 1f);
            if (zones.Length > 0)
            {
                var zone = zones[play.Zone];
                float off = MathF.Abs(play.Arrow - zone.Centre);
                if (off < zone.Width * 0.5f) play.Score += step / zone.Fill;
                else if (off > (zone.Width + zone.Edge) * 0.5f) play.Score -= step / zone.Drain;
                play.Score = Math.Clamp(play.Score, 0f, 1f);
                if (zone.Next >= 0f && play.Score >= zone.Next && play.Zone + 1 < zones.Length) play.Zone++;
            }
            float measure = zones.Length > 0 ? play.Score : play.Arrow;
            if (measure is <= 0f or >= 1f)
            {
                Decide(play, measure >= 1f);
                return;
            }
        }
        float pace = MathF.Abs(play.Arrow - before) / MathF.Max(step, 0.0001f);
        foreach (var (sound, mark, slowest, fastest, up) in play.File.Cues)
            if ((up ? before <= mark && play.Arrow > mark : before > mark && play.Arrow <= mark) && pace >= slowest && pace <= fastest) Cue(play, sound);
        if (play.Arrow != before) play.Falling = play.Arrow < before;
        var (rise, sink) = (play.File[InteractFile.Act], play.File[InteractFile.Lower]);
        play.One.Heave(rise.Own, sink.Own, play.Arrow, play.Falling);
        play.Other.Heave(rise.Other, sink.Other, play.Arrow, play.Falling);
    }

    private void Cue(Interplay play, uint sound)
    {
        string group = _assets.Mount.HashNames.GetValueOrDefault(sound, "");
        foreach (var who in new[] { play.Doer, play.Target })
        {
            if (who.Groups(_assets)?.Find(group)?.Pick((float)_random.NextDouble()) is not { } choice) continue;
            var made = Sound(_assets.Mount.HashNames.GetValueOrDefault(choice.Sample, ""), null);
            made.Entity = play.Target;
            Start(made, 0f);
            return;
        }
    }

    private void Decide(Interplay play, bool won)
    {
        if (play.Part is Part.Ending or Part.Over or Part.SettingDown) return;
        play.Won = won;
        Hush(play);
        _machine.Raise(won ? "entity::INTERACTION_POST_INTERACT_PHASE" : "entity::INTERACTION_POST_FAIL_INTERACT_PHASE", play.Target);
        Enter(play, Part.Ending, won ? InteractFile.Win : InteractFile.Lose);
    }

    private void Finish(Interplay play)
    {
        Leave(play);
        if (!play.Won && play.File.PutsBack && play.Target is not StoryPerson) play.Target.Pose = play.Original;
        if (play.Won && play.What.Once) play.What.Enabled = false;
        _machine.Raise(play.Won ? "entity::INTERACTION_SUCCESS" : "entity::INTERACTION_FAILURE", play.Target);
    }

    private void Leave(Interplay play)
    {
        Hush(play);
        play.Part = Part.Over;
        play.One.Free();
        play.Other.Free();
    }

    private void Hush(Interplay play)
    {
        if (play.Noise != null) Stop(play.Noise);
        play.Noise = null;
    }

    private void Abandon(Interplay play)
    {
        bool carried = !play.Busy;
        Hush(play);
        play.Part = Part.Over;
        if (play.Doer.Valid) play.One.Free();
        if (play.Target.Valid) play.Other.Free();
        if (play.Doer == _hero) _hero.Player?.Shoulder(false);
        Laden(play, false);
        if (!play.Target.Valid) return;
        if (carried) _machine.Raise("entity::PUT_DOWN", play.Target);
        else
        {
            if (play.File.PutsBack && play.Target is not StoryPerson) play.Target.Pose = play.Original;
            _machine.Raise("entity::INTERACTION_FAILURE", play.Target);
        }
    }

    private void Carry(Interplay play)
    {
        (play.Part, play.Time) = (Part.Carrying, 0f);
        play.One.Free();
        play.Hung = play.One.At.AffineInverse() * play.Other.At;
        play.Other.Take(play.File[InteractFile.Hold].Other, true);
        if (play.Doer == _hero) _hero.Player?.Shoulder(true);
        Laden(play, true);
        if (play.What.Once) play.What.Enabled = false;
        _machine.Raise("entity::PICKED_UP", play.Target);
    }

    private void Laden(Interplay play, bool on)
    {
        if (play.Doer is not StoryPerson { Valid: true } bearer) return;
        bearer.Fight.Laden = on;
        var body = bearer.Person.Body;
        body.Shoulder(on ? body.Moves.Clip(play.File[InteractFile.Hold].Own, _assets, body.Model) : null);
    }

    private void SetDown(Interplay play)
    {
        Laden(play, false);
        foreach (string phase in new[] { "PRE_ANIMS", "PRE_INTERACT", "INTERACT" }) _machine.Raise($"entity::INTERACTION_{phase}_PHASE", play.Target);
        play.One.At = play.Doer.Pose;
        play.Other.At = play.One.At * play.Hung;
        if (play.Doer == _hero) _hero.Player!.Lowers();
        Enter(play, Part.SettingDown, InteractFile.SetDown);
    }

    private void Bear()
    {
        if (!Playing) return;
        foreach (var (shot, thing) in _flying)
            if (thing.Valid) thing.Pose = new Transform3D(StoryEntity.Facing(shot.Speed), shot.Place);
        foreach (var play in _plays)
        {
            if (play.Part != Part.Carrying || !play.Doer.Valid || !play.Target.Valid) continue;
            play.Other.At = play.Doer.HoldsAt ?? play.Doer.Pose * play.Hung;
            play.Other.Show((float)GetPhysicsProcessDeltaTime());
        }
    }

    private sealed partial class Later(Action act) : Node
    {
        public override void _PhysicsProcess(double delta) => act();
    }
}
