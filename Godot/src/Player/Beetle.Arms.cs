using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Beetle
{
    private enum Act { None, Fists, Dodges, Tosses, Draws, Sweeps, Holsters, Gathers, Bursts, Blades }

    internal const float MissileHarm = 22f, MissileWide = 3.2f, MineHarm = 15f;
    private const float LaserHarm = 3.5f, Refire = 0.2f, Sighted = 75f, CarSight = 45f, Lingers = 0.7f, Reloads = 1.1f, Untouched = 0.55f;
    private const float FistRange = 17f, FistSpeed = 38f, Beside = 1.05f, Pressed = 0.28f, BeamLong = 55f, BeamHarm = 9f, ShockWide = 12f, Fullest = 1.4f, Ready = 0.45f, BladeLasts = 1.7f;
    private const int MostMines = 5;

    private static readonly (string State, float Lands, float Harm, string Reaction, float Flings)[] Fists =
        [(BeetleData.Fist1, 0.3f, 8f, "Wounded_Big_Left", 0f), (BeetleData.Fist2, 0.1f, 8f, "Wounded_Big_Right", 0f), (BeetleData.Fist3, 0.1f, 14f, "Enter_Prop_Physics", 11f)];

    private Arm? _laser, _missile, _mine, _smoke;
    private GameEntry? _home;
    private Texture2D? _laserArt;
    private MoveSet? _moves;
    private PoseAim? _sight;
    private protected override PoseAim? Sight => _sight;
    private readonly BoneAttachment3D?[] _guns = new BoneAttachment3D?[2];
    private readonly GameEffect?[] _blades = new GameEffect?[2];
    private readonly List<BeetleDevice> _devices = [];
    private readonly List<(Vector3 Place, float Radius)> _threats = [];
    private Node3D? _beam;
    private GameEffect? _glow;
    private Act _act;
    private string _pose = "";
    private int _fist, _side;
    private bool _again, _struck, _left, _further;
    private float _since, _refire, _aims, _reload, _throwing = -1f, _charging = -1f, _charge, _aimTime;
    private IMark? _mark, _prey;
    private Vector3 _way = Vector3.Forward;

    public string Acting => _act.ToString();
    public int Shots { get; private set; }
    public int Missiles { get; private set; }
    public int Mines => _devices.Count(IsInstanceValid);
    public bool Beaming => _beam is { Visible: true };
    private bool Aiming => _aims > 0f;
    private bool Busy => _act is not (Act.None or Act.Blades);
    private float Inclined => _act is Act.Sweeps or Act.Draws or Act.Bursts or Act.Gathers ? Math.Clamp(MathF.Asin(Math.Clamp(_way.Y, -1f, 1f)), -0.9f, 0.7f) : 0f;
    private string? Pose() => _act is Act.None or Act.Blades ? null : _pose;

    internal void Equip(GameAssets assets, GameEntry pack, Skeleton3D rig, MoveSet moves, BeetleEffects effects)
    {
        (_home, _moves, Effects) = (pack, moves, effects);
        var arms = MoveSet.Named(assets, pack, 56, BeetleData.Name) is { } table ? Arm.Read(pack, table.ReadBytes(1 << 20), assets.Mount.HashNames) : [];
        Arm? Called(string name) => arms.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        (_laser, _missile, _mine, _smoke) = (Called("beetle_laser_gun"), Called("beetle_missile"), Called("beetle_device_proxmine_far"), Called("beetle_device_smoke_far"));
        if (_laser is { Streak: { Art: not "" } bolt } gun) _laserArt = assets.ResolveTexture(gun.Item, bolt.Art);
        for (int i = 0; i < 2; ++i)
        {
            if (Joint(rig, i == 0 ? "GUN_ARM_R" : "GUN_ARM_L") is not (>= 0 and var joint)) continue;
            rig.AddChild(_guns[i] = new BoneAttachment3D { Name = i == 0 ? "GunRight" : "GunLeft", BoneName = rig.GetBoneName(joint) });
            if ((_blades[i] = effects.Bladed()) is not { } blade) continue;
            blade.Visible = blade.Emitting = false;
            blade.ProcessMode = ProcessModeEnum.Pausable;
            _guns[i]!.AddChild(blade);
        }
        int chest = Joint(rig, "BIP01 SPINE1") is >= 0 and var spine ? spine : Joint(rig, "BIP01 SPINE");
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), () => _aimTime) { Above = chest, Seamless = true, Legs = 0f });
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private void Enters(Act act, string pose)
    {
        if (_act == Act.Blades && act != Act.Blades) Sheathes();
        (_act, _pose, _since, _struck, _again) = (act, pose, 0f, false, false);
        if (Motion.Selected == pose) Motion.Restart(pose);
    }

    private void Leaves()
    {
        if (_act == Act.Blades) Sheathes();
        _act = Act.None;
        _pose = "";
        (_aims, _throwing, _charging, _mark, _prey) = (0f, -1f, -1f, null, null);
        Dims();
        if (_beam is { Visible: true })
        {
            _beam.Visible = false;
            Tell(TellsDark, Middle);
        }
        _sight?.Follow(null, 0f, 0f);
    }

    private void Dims()
    {
        if (_glow is not { } glow) return;
        _glow = null;
        if (IsInstanceValid(glow)) glow.QueueFree();
        Tell(TellsDim, Middle);
    }

    private void Sheathes()
    {
        Bares(false);
        Tell(TellsSheathed, Middle);
    }

    private float Lasts => Motion.Duration(_pose);

    private IMark? Aimed(float reach) => City?.Life?.InSight(Middle + Up * 0.4f, Gaze, reach, _mark) ?? City?.Life?.Vehicle(Middle + Up * 0.4f, Gaze, MathF.Min(reach, CarSight));

    private bool Dodge(Vector3 direction)
    {
        _threats.Clear();
        City?.Life?.Threats(Middle, 9f, _threats);
        if (Busy || _threats.Count == 0) return false;
        var enemy = _threats.MinBy(t => t.Place.DistanceSquaredTo(Middle)).Place;
        var gap = (enemy - Middle).Slide(Up);
        if (gap.IsZeroApprox()) return false;
        float side = gap.Normalized().Cross(Up).Dot(direction.Normalized());
        if (MathF.Abs(side) < 0.5f) return false;
        Facing = gap.Normalized();
        Enters(Act.Dodges, side > 0f ? BeetleData.DodgesRight : BeetleData.DodgesLeft);
        Sounds?.Play("BURST", 0.8f, 2);
        return true;
    }

    protected override void PressAttack(string button)
    {
        if (button == "Kick")
        {
            _throwing = 0f;
            return;
        }
        if (_fast)
        {
            if (_act != Act.Blades) Unsheathes();
            return;
        }
        if (_act == Act.Fists)
        {
            _again = true;
            return;
        }
        if (Busy) return;
        _fist = 0;
        Strides();
    }

    private void Strides()
    {
        _prey = Aimed(FistRange) ?? (City?.Life?.Seek(Middle, Onward, false) is var (mark, zone) && zone <= Traffic.CityLife.Targeted ? mark : null);
        if (_prey != null && _prey.Place.DistanceTo(Middle) > FistRange) _prey = null;
        Enters(Act.Fists, Fists[_fist].State);
        if (_fist == 0) Sounds?.Play("BURST", 0.8f, 2);
    }

    private void Unsheathes()
    {
        Enters(Act.Blades, "");
        Bares(true);
        Tell(TellsBlades, Middle);
        City?.BeginPropAttack();
        Sounds?.Play("beetle_sweeps", 0.8f, 1);
        Sounds?.Play("BURST", 1f, 2);
    }

    public override void _Input(InputEvent input)
    {
        if (!Frontend.ChatBox.Writes && !Deaf && !Frozen && !RaceLocked && !Led && Binds.Read(input) is InputEventKey { Echo: false, PhysicalKeycode: Key.G } or InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder })
        {
            HoldFeed(input.IsPressed());
            return;
        }
        base._Input(input);
    }

    public void HoldFeed(bool held)
    {
        if (held)
        {
            if (!Busy && !Stricken && !Down) _charging = 0f;
            return;
        }
        if (_charging is >= 0f and < Pressed && !Busy) Sweeps();
        _charging = -1f;
    }

    private void Sweeps()
    {
        Points();
        Enters(Act.Draws, BeetleData.Draws);
        Sounds?.Play("beetle_sweeps", 1f, 1);
    }

    private void Points()
    {
        _mark = Aimed(Sighted);
        var way = _mark is { } mark ? mark.Place - Middle : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
        if (_way.Slide(Up) is var level && level.LengthSquared() > 1e-3f) Facing = level.Normalized();
    }

    private void ActStep(float dt)
    {
        _since += dt;
        _refire -= dt;
        _reload -= dt;
        _aims -= dt;
        _aimTime += dt;
        _devices.RemoveAll(d => !IsInstanceValid(d) || d.IsQueuedForDeletion());
        if ((Stricken || Down || Underwater) && (_act != Act.None || Aiming)) Leaves();
    }

    private void Arms(Vector3 direction, bool both, float dt)
    {
        if (_throwing >= 0f)
        {
            bool held = !Deaf && (Binds.Down(Key.E) || Binds.Down(Key.Alt) || Binds.Down(JoyButton.Y));
            _throwing += dt;
            if (!held || _throwing > Pressed)
            {
                if (!Busy) Tosses(_throwing > Pressed);
                _throwing = -1f;
            }
        }
        if (_charging >= 0f && !Busy && (_charging += dt) > Pressed) Gathers();
        if (both && _reload <= 0f && !Busy) Launches();
        if (Controls.Shot != 0 && !Busy && !both && _act != Act.Blades) Fires();
        Sights(direction, dt);
    }

    private Vector3 Muzzle(int side) => _guns[side] is { } gun && gun.IsInsideTree() ? gun.GlobalPosition : Middle + Up * 0.4f + Onward * 0.6f;

    private void Fires()
    {
        if (!Aiming) _refire = MathF.Max(_refire, 0.12f);
        _aims = Lingers;
        if (_refire > 0f || _laser is not { } gun || _home is not { } home) return;
        _refire = Refire;
        _aimTime = 0f;
        Shots++;
        var from = Muzzle(0) + _way * 0.3f;
        var way = _way;
        if (_mark is { Around: true } mark)
        {
            var gap = mark.Place + Up * 0.15f - from;
            if (gun.Streak is { Speed: > 1f } streak && City?.Life is { } life) gap += life.Drift(mark) * MathF.Min(1f, gap.Length() / streak.Speed);
            if (gap.Normalized().Dot(_way) > 0.5f) way = gap.Normalized();
        }
        else way = Sighting(from) ?? way;
        City?.Life?.HeroFires(gun, home, _guns[0], from, way, new Blow(LaserHarm, Harm.Shot, way, "Wounded_Upper", "", 0.35f, true) { Binds = 0.1f }, 0f, _mark);
        Tell(TellsLaser, Meets(from, from + way * LaserFar, 0.2f) ?? from + way * LaserFar);
        Sounds?.Play("beetle_laser", 0.6f, 3);
        Pads.Shake(0.15f, 0f, 0.06f);
    }

    private Vector3? Sighting(Vector3 from) =>
        Ray(Camera.GlobalPosition + Gaze * 5f, Camera.GlobalPosition + Gaze * 140f) is { } seen && (seen.Position - from).Normalized() is var toward && toward.Dot(Gaze) > 0.7f ? toward : null;

    private void Launches()
    {
        if (_missile?.Missile is not { } what || GetParent() is not { } world) return;
        _reload = Reloads;
        _aims = Lingers;
        _aimTime = 0f;
        _refire = 0.35f;
        Missiles++;
        _mark = Aimed(Sighted * 1.3f);
        var from = Muzzle(0) + Onward * 0.3f;
        var way = _mark is { } mark ? (mark.Place - from).Normalized() : Sighting(from) ?? Gaze;
        world.AddChild(new BeetleMissile(this, what, from, way, _mark));
        Tell(TellsMissile, _mark is { } goal ? goal.Place : Meets(from, from + way * LaserFar, 0.2f) ?? from + way * LaserFar);
        Sounds?.Play("beetle_missile", 1f, 2);
        Pads.Shake(0.5f, 0.3f, 0.15f);
    }

    private void Tosses(bool smokes)
    {
        if (_fast)
        {
            Casts(smokes, true);
            Sounds?.Play("cable_shot", 0.5f);
            return;
        }
        Points();
        bool near = _mark is { } mark && mark.Place.DistanceTo(Middle) < 9f;
        Enters(Act.Tosses, near ? BeetleData.Tosses : BeetleData.Lobs);
        _further = smokes;
    }

    private void Casts(bool smokes, bool drops)
    {
        if ((smokes ? _smoke : _mine)?.Missile is not { } what || GetParent() is not { } world) return;
        int hand = Joint(Rig, "BIP01 R HAND");
        var from = drops || hand < 0 ? GlobalPosition + Up * 0.2f : (Rig.GlobalTransform * Rig.GetBoneGlobalPose(hand)).Origin + Onward * 0.3f;
        Vector3 speed;
        if (drops) speed = Velocity * 0.7f + Vector3.Down * 6f;
        else
        {
            var goal = _mark is { Around: true } mark ? mark.Place - Up * 0.4f + (City?.Life?.Drift(mark) ?? Vector3.Zero) * 0.5f : Ray(Camera.GlobalPosition + Gaze * 4f, Camera.GlobalPosition + Gaze * 38f)?.Position ?? Middle + Onward * 18f + Vector3.Down * 2f;
            speed = GameSpace.ToGodot((what with { Speed = 25f }).Aim(GameSpace.ToGodot(from), GameSpace.ToGodot(goal)));
        }
        var made = new BeetleDevice(this, what, from, speed, smokes);
        world.AddChild(made);
        Tell(TellsFrom, from);
        Tell(smokes ? TellsSmoke : TellsMine, from + speed);
        if (smokes) return;
        _devices.Add(made);
        if (_devices.Count > MostMines && _devices[0] is var oldest && IsInstanceValid(oldest)) oldest.Ends();
    }

    private void Gathers()
    {
        _charging = -1f;
        _charge = 0f;
        Points();
        Enters(Act.Gathers, BeetleData.Gathers);
        Sounds?.Play("beetle_gathers", 0.8f, 1);
        Glows();
        Tell(TellsCharge, Middle);
    }

    private bool HoldsCharge => !Deaf && (Binds.Down(Key.G) || Binds.Down(JoyButton.LeftShoulder));

    private void Shocks()
    {
        Dims();
        float full = Math.Clamp((_charge - Ready) / (Fullest - Ready), 0f, 1f), wide = Mathf.Lerp(7f, ShockWide, full), harm = Mathf.Lerp(15f, 32f, full);
        var at = Middle;
        Strikes("BEETLE_SHOCKWAVE", harm, "Enter_Prop_Physics", at, at + Up * 0.1f, wide, true, 9f + 7f * full);
        City?.Life?.Bowls(at, at + Up * 0.1f, wide * 0.8f, Up * (6f + 5f * full), 5f, (int)(8f + 14f * full));
        City?.Shake(at, 0f, wide, 40f + 60f * full);
        City?.Life?.ReportDanger(at);
        Flash(BeetleEffects.Shocks, at);
        Sounds?.Play("beetle_shock", 1f, 2);
        if (Afar == null) Shake(0.1f, 15f, 0.5f);
        Pads.Shake(0.8f, 1f, 0.35f);
    }

    internal Vector3? Meets(Vector3 from, Vector3 to, float spare)
    {
        var solid = Ray(from, to)?.Position;
        var body = City?.Life?.Along(from, to, spare);
        return body is { } him && (solid is not { } wall || him.DistanceSquaredTo(from) < wall.DistanceSquaredTo(from)) ? him : solid;
    }

    internal bool Touches(Vector3 from, Vector3 to) => City?.Life?.Along(from, to, 0.2f) != null;

    internal bool Detects(Vector3 at, float near)
    {
        _threats.Clear();
        City?.Life?.Threats(at, near + 0.6f, _threats);
        return _threats.Count > 0 || City?.Life?.Rumbles(at, near) == true;
    }

    internal void Explodes(Vector3 at, float radius, float harm, string noise)
    {
        Flash(BeetleEffects.Booms, at);
        City?.Life?.Blasts(at, radius, harm);
        City?.Life?.ReportDanger(at);
        Sounds?.Play(noise, Math.Clamp(1.25f - at.DistanceTo(Middle) / 90f, 0.15f, 1f), 3);
        if (at.DistanceTo(Middle) < 16f && Afar == null) Shake(0.08f, 12f, 0.35f);
    }

    internal void Chokes(Vector3 at, float wide)
    {
        Strikes("BEETLE_SMOKE", 1.5f, "Wounded_Upper", at, at + Up * 0.1f, wide);
        City?.BeginPropAttack();
    }

    private void Sights(Vector3 direction, float dt)
    {
        if (_sight == null) return;
        if (!Aiming || Busy)
        {
            _sight.Follow(null, 0f, 0f);
            return;
        }
        _mark = Aimed(Sighted);
        var from = Middle + Up * 0.4f;
        var way = _mark is { } mark ? mark.Place + Up * 0.15f - from : Gaze;
        if (!way.IsZeroApprox()) _way = way.Normalized();
        var level = _way.Slide(Up);
        if (level.IsZeroApprox()) level = Onward;
        string clip = _aimTime < 0.5f ? "btl_fireright_meta" : "btl_aimright_meta";
        if ((_moves?.Aimed(clip) ?? _moves?.Aimed(clip.Replace("btl", "Btl"))) is not { } aim) return;
        static float Share(float sine, float least, float span, out float covered)
        {
            float share = span > 0f ? Math.Clamp((sine - least) / span, 0f, 1f) : 0.5f;
            covered = span > 0f ? MathF.Asin(Math.Clamp(least + share * span, -1f, 1f)) : 0f;
            return share;
        }
        float round = Math.Clamp(Onward.SignedAngleTo(level.Normalized(), Up), -1.4f, 1.4f), high = MathF.Asin(Math.Clamp(_way.Y, -1f, 1f));
        float across = Share(-MathF.Sin(round), aim.Leftmost, aim.Sweep, out float right), up = Share(MathF.Sin(high), aim.Lowest, aim.Rise, out float raised);
        _sight.Follow(aim, across, up);
        var further = new Basis(Up, round + right) * new Basis(Vector3.Right, high - raised);
        var rig = Rig.Basis.Orthonormalized();
        _sight.Further = (rig.Inverse() * further * rig).Orthonormalized();
    }

    private bool Leads(float dt)
    {
        switch (_act)
        {
            case Act.Dodges:
                float now = MathF.Min(_since, Lasts);
                Velocity = Carry(_pose, MathF.Max(0f, now - dt), now) / dt;
                if (Velocity.Y < 0f && Over(1f) is < 0.4f) Velocity = Velocity.Slide(Up);
                return true;
            case Act.Fists:
                Velocity = Closes(dt);
                return true;
            case Act.Draws or Act.Sweeps or Act.Holsters or Act.Bursts or Act.Gathers or Act.Tosses:
                var want = Pushed * 4f;
                if (Rises) want += Up * 5f;
                else if (Over(1.2f) is < 0.8f and var low) want += Up * (1f - low) * 5f;
                Velocity = Velocity.MoveToward(want, 40f * dt);
                _roll = Mathf.Lerp(_roll, 0f, 1f - MathF.Exp(-8f * dt));
                return true;
        }
        return false;
    }

    private Vector3 Closes(float dt)
    {
        float lands = Fists[_fist].Lands, left = lands - _since;
        if (_prey is { Around: true } prey)
        {
            var gap = prey.Place - Middle;
            var flat = gap.Slide(Up);
            if (flat.LengthSquared() > 1e-3f) Facing = Turn(Onward, flat.Normalized(), Up, dt, 25f, 0.9999f);
            if (_struck) return Vector3.Zero;
            var goal = prey.Place - (gap.LengthSquared() > 1e-3f ? (flat.IsZeroApprox() ? Onward : flat.Normalized()) : Onward) * Beside;
            goal.Y = MathF.Max(goal.Y, prey.Place.Y);
            var way = goal - Middle;
            if (way.Length() > 1.3f && left < 0.08f) _since = lands - 0.08f;
            return (way / MathF.Max(dt, left)).LimitLength(FistSpeed);
        }
        return _struck ? Velocity.MoveToward(Vector3.Zero, 60f * dt) : Onward * 12f;
    }

    private void Works(float dt)
    {
        switch (_act)
        {
            case Act.Dodges when _since >= Lasts: Leaves(); break;
            case Act.Fists: Punches(); break;
            case Act.Tosses:
                if (!_struck && _since >= (_pose == BeetleData.Tosses ? 0.23f : 0.25f))
                {
                    _struck = true;
                    Casts(_further, false);
                }
                if (_since >= Lasts - 0.05f || _struck && _since > 0.45f && (Pushed != Vector3.Zero || Controls.Swing != 0)) Leaves();
                break;
            case Act.Draws when _since >= Lasts:
                (_side, _left) = (0, true);
                City?.BeginPropAttack();
                Enters(Act.Sweeps, BeetleData.SweepsLeft);
                break;
            case Act.Sweeps: Beams(); break;
            case Act.Holsters when _since >= Lasts || _since > 0.2f && (Pushed != Vector3.Zero || Controls.Swing != 0): Leaves(); break;
            case Act.Gathers:
                _charge += dt;
                if (_pose == BeetleData.Gathers && _since >= Lasts) _pose = BeetleData.Holds;
                if (_glow is { } glow && IsInstanceValid(glow)) glow.Scale = Vector3.One * Mathf.Lerp(0.05f, 1.1f, MathF.Min(1f, _charge / Fullest));
                if (_charge < Ready || HoldsCharge && _charge < 4f) break;
                Shocks();
                Enters(Act.Bursts, BeetleData.Bursts);
                break;
            case Act.Bursts when _since >= Lasts || _since > 0.4f && (Pushed != Vector3.Zero || Controls.Swing != 0): Leaves(); break;
            case Act.Blades: Cuts(dt); break;
        }
    }

    private void Punches()
    {
        var (_, lands, harm, reaction, flings) = Fists[_fist];
        if (!_struck && _since >= lands)
        {
            _struck = true;
            var ahead = Onward;
            int hits = Strikes("BEETLE_FIST", harm, reaction, Middle, Middle + ahead * 1.4f, 0.8f, true, flings);
            if (_fist == 2) hits += City?.Life?.Bowls(Middle, Middle + ahead * 1.6f, 0.9f, ahead * 9f + Up * 4f, 3f, 6) ?? 0;
            if (hits > 0) Pads.Shake(0.5f, 0.5f, 0.15f);
        }
        if (_struck && _again && _since >= lands + 0.16f)
        {
            _fist = (_fist + 1) % Fists.Length;
            Strides();
            return;
        }
        if (_since >= Lasts || _struck && _since > lands + 0.28f && (Pushed != Vector3.Zero || Controls.Swing != 0)) Leaves();
    }

    private void Beams()
    {
        bool on = _since is > 0.06f && _since < Lasts - 0.04f;
        if (!on && _beam != null) _beam.Visible = false;
        if (on && _guns[0] is { } gun)
        {
            var from = gun.GlobalPosition;
            var goal = _mark is { Around: true } mark ? (mark.Place - from).Normalized() : _way;
            var way = Dipped(gun, Math.Clamp(MathF.Asin(Math.Clamp(goal.Y, -1f, 1f)), -1.2f, 0.7f));
            float far = Ray(from, from + way * BeamLong) is { } wall ? wall.Position.DistanceTo(from) : BeamLong;
            Shines(from, way, far);
            if (_left) Tell(_side == 0 ? TellsLeft : TellsRight, from + way * 10f);
            Strikes("BEETLE_BEAM", BeamHarm, "Knock_Down_Blow", from, from + way * far, 0.85f, _left, 4f);
            Strikes("BEETLE_BEAM", BeamHarm, "Knock_Down_Blow", from - Up * 0.9f, from - Up * 0.9f + way * far, 0.85f, false, 4f);
            _left = false;
            if (Engine.GetPhysicsFrames() % 4 == 0)
            {
                City?.Life?.Bowls(from, from + way * far, 0.5f, way * 5f + Up * 5f, 2f, 7);
                if (far < BeamLong) Flash(BeetleEffects.Zaps, from + way * (far - 0.1f));
            }
            Sounds?.Hold("beetle_beam", 0.9f, 1f);
        }
        if (_since < Lasts) return;
        if (_side++ == 0)
        {
            _left = true;
            Enters(Act.Sweeps, BeetleData.SweepsRight);
            return;
        }
        if (_beam != null) _beam.Visible = false;
        Enters(Act.Holsters, BeetleData.Holsters);
    }

    private void Cuts(float dt)
    {
        var ahead = Velocity.Length() > 1f ? Velocity.Normalized() : Onward;
        float step = Velocity.Length() * dt;
        bool anew = _since > 0.4f;
        if (anew && !_struck) _struck = true;
        int hits = Strikes("BEETLE_BLADE", 16f, "Enter_Prop_Physics", Middle - ahead * step, Middle + ahead * (step + 1f), 1.5f, false, 13f);
        int cars = City?.Life?.Bowls(Middle, Middle + ahead * (1f + step), 1.1f, ahead * 16f + Up * 6f, 3f, 14) ?? 0;
        if (hits + cars > 0)
        {
            Pads.Shake(0.6f, 0.8f, 0.2f);
            if (cars > 0) Sounds?.Play("hit_car", 1f, 2);
        }
        if (!_fast || _since > BladeLasts) Leaves();
    }
}
