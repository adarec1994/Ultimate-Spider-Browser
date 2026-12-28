using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Linq;

namespace SpiderBrowser.Player;

public partial class Sable
{
    private enum Act { Away, Draws, Ready, Fires, Stows, Raises, Charges, Blasts, Lowers }
    private const int Pistol = 0, Blaster = 1;

    private readonly record struct Handling(string Clip, int Gun, float Rate, float Until, float Comes = -1f, float Goes = -1f, bool Round = false);

    private static Handling About(Act act) => act switch
    {
        Act.Draws => new("ss_drawgun_meta", Pistol, 2.4f, 0.62f, Comes: 0.2f),
        Act.Ready => new("ss_aimgun_meta", Pistol, 1f, 1.3f, Comes: 0f, Round: true),
        Act.Fires => new("ss_firegun_meta", Pistol, 1.1f, 0.33f, Comes: 0f),
        Act.Stows => new("ss_holstergun_meta", Pistol, 1f, 0.3f, Comes: 0f, Goes: 0.17f),
        Act.Raises => new("ss_blasterdraw", Blaster, 2.4f, 1.17f, Comes: 0.1f),
        Act.Charges => new("ss_blastercharge", Blaster, 1f, float.PositiveInfinity, Comes: 0f, Round: true),
        Act.Blasts => new("ss_blasterfire", Blaster, 1f, 0.8f, Comes: 0f),
        _ => new("ss_blasterholster", Blaster, 2f, 0.77f, Comes: 0f, Goes: 0.5f)
    };

    private const float Long = 0.22f, Quickest = 0.35f, Fullest = 1.5f;
    private const float PistolShot = 0.07f, BlasterShot = 0.2f, PistolHarm = 2f, WeakBlast = 7f, StrongBlast = 16f, WeakReach = 1.2f, StrongReach = 3f;
    private const float Sighted = 45f, FurthestRound = 1.45f, LegsSettle = 0.15f;

    private Arm[] _arms = [];
    private BoneAttachment3D?[] _guns = [];
    private MoveSet? _moves;
    private PoseAim? _sight;
    private protected override PoseAim? Sight => _sight;
    private GameAssets? _assets;
    private GameEntry? _home;
    private GameEffect? _gathers;
    private Act _act;
    private float _actTime, _trigger = -1f, _charge;
    private int _wanted;
    private IMark? _mark;
    private Vector3 _way = Vector3.Forward;
    public string Handles => _act.ToString();
    public int Shots { get; private set; }

    internal void Equip(GameAssets assets, GameEntry pack, Skeleton3D rig, MoveSet moves)
    {
        (_assets, _home, _moves) = (assets, pack, moves);
        if (MoveSet.Named(assets, pack, 56, "sable") is not { } table) return;
        _arms = Arm.Read(pack, table.ReadBytes(1 << 20), assets.Mount.HashNames);
        _guns = new BoneAttachment3D?[_arms.Length];
        for (int i = 0; i < _arms.Length; ++i)
        {
            if (_arms[i].Model is not { } model || Joint(rig, _arms[i].Bone) is not (>= 0 and var joint)) continue;
            var held = _guns[i] = new BoneAttachment3D { Name = $"Weapon{i}", BoneName = rig.GetBoneName(joint), Visible = false };
            held.AddChild(assets.Build(model, out _, out _, animate: false));
            rig.AddChild(held);
        }
        rig.AddChild(_sight = new PoseAim(rig.GetParent().GetNode<AnimationPlayer>("AnimationPlayer"), () => Motion is null ? 0f : Shown) { Above = rig.FindBone("spine"), Seamless = true });
    }

    private static int Joint(Skeleton3D rig, string name) => rig.FindBone(ClipSignal.BoneName(name)) is >= 0 and var bone ? bone : rig.FindBone(name.ToLowerInvariant());

    private float Shown => About(_act) is { Round: true } round && _assets != null && Rounds(round.Clip) is > 0f and var length ? _actTime % length : _actTime;
    private float Rounds(string clip) => _moves?.All.FirstOrDefault(m => m.Clip == clip)?.Length ?? 0f;

    private void Take(Act act)
    {
        (_act, _actTime) = (act, 0f);
        if (act == Act.Charges)
        {
            _charge = 0f;
            Gather();
        }
        else if (act != Act.Blasts) Scatter();
        Reveal();
    }

    private void Stow()
    {
        (_wanted, _mark) = (0, null);
        if (_act == Act.Away) return;
        _act = Act.Away;
        Scatter();
        Reveal();
        TellHeld(0f);
        _sight?.Follow(null, 0f, 0f);
    }

    private void Reveal()
    {
        var now = About(_act);
        for (int i = 0; i < _guns.Length; ++i)
            if (_guns[i] is { } gun) gun.Visible = _act != Act.Away && i == now.Gun && _actTime >= now.Comes && (now.Goes < 0f || _actTime < now.Goes);
    }

    private void GunStep(Vector3 direction, float dt)
    {
        bool down = Controls.Shot != 0 && Controls.Swing == 0 && !_spent && _haul == null && _grabbing == null && _arms.Length > Blaster && Allows("web_splat");
        float held = _trigger;
        _trigger = down ? held < 0f ? 0f : held + dt : -1f;
        bool pressed = down && held < 0f, released = !down && held >= 0f && Controls.Shot == 0;
        if (_act is Act.Draws or Act.Ready or Act.Fires)
        {
            if (pressed) _wanted = Math.Min(2, _wanted + 1);
            if (_trigger >= 1.6f * Long) Take(Act.Raises);
        }
        else if (_act is Act.Away or Act.Stows or Act.Lowers)
        {
            if (_trigger >= Long) Take(Act.Raises);
            else if (released && held < Long)
            {
                _wanted = 1;
                Take(Act.Draws);
            }
        }
        if (_act == Act.Away) return;
        var now = About(_act);
        float before = _actTime;
        _actTime += dt * now.Rate;
        if (_act == Act.Charges) _charge += dt;
        if (_act == Act.Fires && before < PistolShot && _actTime >= PistolShot)
        {
            _wanted = Math.Max(0, _wanted - 1);
            Shoot(Pistol, PistolHarm, "Wounded_Upper", 0f);
        }
        if (_act == Act.Blasts && before < BlasterShot && _actTime >= BlasterShot)
        {
            Scatter();
            float full = Math.Clamp((_charge - Quickest) / (Fullest - Quickest), 0f, 1f);
            Shoot(Blaster, Mathf.Lerp(WeakBlast, StrongBlast, full), full > 0.5f ? "Blast_Up" : "Knock_Down_Blow", Mathf.Lerp(WeakReach, StrongReach, full));
        }
        Act? next = _act switch
        {
            Act.Ready when _wanted > 0 => Act.Fires,
            Act.Charges when !down && _charge >= Quickest => Act.Blasts,
            _ when _actTime < now.Until => null,
            Act.Draws or Act.Fires => _wanted > 0 ? Act.Fires : Act.Ready,
            Act.Ready => Act.Stows,
            Act.Raises => Act.Charges,
            Act.Blasts => down ? Act.Charges : Act.Lowers,
            _ => Act.Away
        };
        if (next == Act.Away)
        {
            Stow();
            return;
        }
        if (next is { } then) Take(then);
        Reveal();
        TellHeld(dt);
        Point(direction, dt);
    }

    private void Point(Vector3 direction, float dt)
    {
        var from = Middle + Up * 0.45f;
        var eye = -Camera.GlobalBasis.Z;
        if (_act is not (Act.Stows or Act.Lowers)) _mark = City?.Life?.InSight(from, eye, Sighted, _mark);
        var way = _mark is { } mark ? mark.Place + Up * 0.25f - from : eye with { Y = Math.Clamp(eye.Y + 0.12f, -0.35f, 0.9f) };
        if (!way.IsZeroApprox()) _way = way.Normalized();
        var level = _way.Slide(Up);
        if (level.IsZeroApprox()) level = Facing;
        level = level.Normalized();
        bool still = IsOnFloor() && direction.IsZeroApprox() && Line == WebLine.None;
        if (still) Facing = Turn(Facing, level, Up, dt, 14f, 0.9995f);
        float round = Math.Clamp(Facing.Slide(Up).Normalized().SignedAngleTo(level, Up), -FurthestRound, FurthestRound), high = MathF.Asin(Math.Clamp(_way.Y, -1f, 1f));
        var clip = About(_act).Clip;
        var aim = _moves?.Aimed(clip) ?? new AimedClip(clip, clip, clip, clip, 0f, 0f, 0f, 0f);
        float Share(float sine, float least, float span, out float covered)
        {
            float share = span > 0f ? Math.Clamp((sine - least) / span, 0f, 1f) : 0.5f;
            covered = span > 0f ? MathF.Asin(Math.Clamp(least + share * span, -1f, 1f)) : 0f;
            return share;
        }
        float across = Share(-MathF.Sin(round), aim.Leftmost, aim.Sweep, out float right), up = Share(MathF.Sin(high), aim.Lowest, aim.Rise, out float raised);
        if (_sight == null) return;
        _sight.Follow(aim, across, up);
        _sight.Legs = Mathf.MoveToward(_sight.Legs, still && Velocity.Slide(Up).Length() < 0.5f ? 1f : 0f, dt / LegsSettle);
        var further = new Basis(Up, round + right) * new Basis(Vector3.Right, high - raised);
        var rig = Rig.Basis.Orthonormalized();
        _sight.Further = (rig.Inverse() * further * rig).Orthonormalized();
    }

    private Vector3 Muzzle(int gun) => _guns[gun] is { } held && held.IsInsideTree() ? held.GlobalTransform * GameSpace.ToGodot(_arms[gun].Start) : Middle + Up * 0.45f + _way * 0.6f;

    private void Shoot(int gun, float harm, string reaction, float blast)
    {
        Shots++;
        var from = Muzzle(gun);
        var way = _way;
        if (_mark is { Around: true } mark)
        {
            var gap = mark.Place + Up * 0.2f - from;
            if (_arms[gun].Streak is { Speed: > 1f } streak && City?.Life is { } life) gap += life.Drift(mark) * MathF.Min(1f, gap.Length() / streak.Speed);
            way = gap.Normalized();
        }
        City?.Life?.HeroFires(_arms[gun], _home!, _guns[gun], from, way, new Blow(harm, Harm.Shot, way, reaction, "", 0.3f, true) { Binds = 1f }, blast, _mark);
        TellShot(gun, from, way, blast);
        if (blast > 0f && !IsOnFloor() && Line == WebLine.None) Velocity -= way * 5f;
        Pads.Shake(blast > 0f ? 0.8f : 0.2f, blast > 0f ? 0.8f : 0f, blast > 0f ? 0.25f : 0.08f);
    }

    private void Gather()
    {
        Scatter();
        if (Afar == null) Sounds?.Play("blaster_gathers", 0.7f);
        Tell(TellsCharge, Middle);
        if (_guns.ElementAtOrDefault(Blaster) is not { } gun || _home?.Children.FirstOrDefault(e => e.Type == 4 && e.Hash == GameAssets.Hash("FX_SABLE_CHRGUP")) is not { } entry ||
            GameEffect.Create(_assets!, entry, quiet: true) is not { } glow) return;
        glow.Kept = true;
        glow.ProcessMode = ProcessModeEnum.Pausable;
        gun.AddChild(glow);
        glow.Position = GameSpace.ToGodot(_arms[Blaster].Start);
        _gathers = glow;
    }

    private void Scatter()
    {
        if (_gathers is not { } glow) return;
        _gathers = null;
        if (IsInstanceValid(glow)) glow.QueueFree();
        Tell(TellsScatter, Middle);
    }
}
