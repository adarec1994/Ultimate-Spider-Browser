using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Slight = 1f / 2000f;
    internal bool Visiting { get; set; }
    internal bool Hosts { get; set; }
    internal int Seat { get; set; }
    internal byte[] Taken { get; set; } = [];
    internal HeroRole? Lent { get; set; }
    internal bool Cast { get; set; }
    internal bool Casts => Story is { Finished: false, Roams: false };
    private readonly SortedDictionary<int, Ally> _allies = [];
    private readonly HashSet<int> _refused = [];
    internal IEnumerable<Ally> Allies => _allies.Values.Where(a => a.Alive);
    internal IEnumerable<Ally> Others => _allies.Values.Where(a => a.Shown);
    internal IEnumerable<Ally> Mates => Visiting ? [] : Others;
    internal Ally? AllyOf(int number) => _allies.GetValueOrDefault(number) is { Alive: true } ally ? ally : null;
    public bool PartnerShown => Others.Any();
    internal bool Leads => Hosts && _allies.Count > 0;
    internal bool LeadsMission => Leads && Story?.Missions is { Active: true } or { Loading: true };
    public int PartnerCount => Others.Count();
    public Vector3 PartnerPlace => Allies.FirstOrDefault()?.Place ?? Vector3.Zero;
    public string PartnerName => string.Join(" ", Allies.Select(a => $"{a.Role.Name}:{a.Suit.Pack}"));
    internal string OwnTitle { get; set; } = "";

    private bool Open(HeroRole role) => !Cast || (Visiting ? role == Lent || role.Joins && Array.IndexOf(Taken, (byte)Array.IndexOf(HeroRole.All, role)) < 0 : !Hosts || role == HeroRole.Spider || role == HeroRole.Venom);

    internal bool BeVisitor(HeroRole role)
    {
        if (_hero == null || Story != null) return false;
        if (Tokens?.Racing == true) RaceInput("cancel");
        Visiting = true;
        Tokens?.Forget();
        _webhead = role;
        return Role == role ? Dress(Worn(role)) : SwitchHero(role, false);
    }

    internal void DefaultToSpidey(bool beaten)
    {
        if (!(Story?.Finished ?? beaten) && Role != HeroRole.Spider) ChooseHero(HeroRole.Spider);
    }

    internal Pose Strike(float now, List<(uint, float)> sounds)
    {
        var pose = new Pose { Sent = now };
        if (!Loaded || !_playing || _hero is not { Visible: true, Rig: not null } hero) return pose;
        var rig = hero.Rig;
        var stance = hero.Visual.GlobalTransform;
        (pose.Here, pose.Rains, pose.Sky) = (true, IsRaining || Tale is { Raining: true }, (byte)((int)Sky | CatsTold << 2 | (Story is { MustAbort: true } || WeatherAsked <= 0 ? 0 : (int)_weather.Now) << 4 | (Casts ? 128 : 0)));
        (pose.Role, pose.Suit) = ((byte)Math.Max(0, Array.IndexOf(HeroRole.All, Role)), GameAssets.Hash(Worn(Role).Pack));
        (pose.Place, pose.Turn) = (stance.Origin, stance.Basis.GetRotationQuaternion());
        (pose.Posture, pose.Points, pose.Most, pose.Unhurt) = (hero.Does(), hero.HitPoints, hero.MostHitPoints, hero.Unhurt);
        (pose.Speed, pose.Ahead) = (hero.Velocity, hero.Facing);
        pose.Attack = hero.CurrentAttack is { } attack ? GameAssets.Hash(attack.Name) : 0;
        var eye = (GetViewport()?.GetCamera3D() ?? hero.Camera).GlobalTransform;
        (pose.Eye, pose.Look) = (eye.Origin, -eye.Basis.Z);
        pose.Bones = new Quaternion[rig.GetBoneCount()];
        var aims = hero.Aiming;
        for (int i = 0; i < pose.Bones.Length; i++)
        {
            pose.Bones[i] = i < aims.Length ? aims[i] : rig.GetBonePoseRotation(i);
            var at = rig.GetBonePosePosition(i);
            if (at.DistanceSquaredTo(rig.GetBoneRest(i).Origin) > Slight * Slight) pose.Moves.Add(((byte)i, at));
        }
        SymbioteChain.Tell(rig, pose.Moves);
        if (hero.Web is WebStrand { Visible: true } web) pose.Web = web.Points;
        pose.Sounds.AddRange(sounds);
        return pose;
    }

    internal bool Host(int number, string name, byte role, uint suit)
    {
        if (role >= HeroRole.All.Length || _runtime == null || !Loaded) return false;
        var who = HeroRole.All[role];
        var worn = Array.Find(who.Suits, s => GameAssets.Hash(s.Pack) == suit) ??
            (_runtime.Mount.HashNames.TryGetValue(suit, out var pack) ? new HeroCostume(0, pack.ToUpperInvariant(), "") : HeroCostume.Default(who.Symbiote));
        if (!who.Available(_runtime)) (who, worn) = (HeroRole.Spider, HeroCostume.Default(false));
        else if (!who.Roams && !worn.Available(_runtime))
            worn = Array.Find(who.Suits, s => s.Pack == worn.Pack + "_COSTUME" && s.Available(_runtime)) ?? HeroCostume.Default(who.Symbiote);
        if (AllyOf(number) is { } now && now.Role == who && now.Suit == worn)
        {
            now.Name = name;
            return true;
        }
        if (_refused.Contains(number)) return false;
        Farewell(number);
        Ally ally;
        try { ally = _allies[number] = Ally.Create(this, _runtime, who, worn, number, name); }
        catch (Exception e)
        {
            _refused.Add(number);
            GD.PushWarning($"[Online] Cannot show the other player as {who.Name}: {e.Message}");
            return false;
        }
        if (!Visiting)
            ally.Body.Afar!.Struck = (blow, momentum) =>
            {
                if (Out == null) return false;
                Out.AddTo(number, News.Smite, to =>
                {
                    to.Blow(blow);
                    to.Way(momentum);
                });
                return true;
            };
        _layers.Add((Node3D)ally.Body);
        SetCityVolume(_musicGain, _effectsGain);
        return true;
    }

    private void Farewell(int number)
    {
        if (!_allies.Remove(number, out var ally)) return;
        if (ally.Alive) _layers.Remove((Node3D)ally.Body);
        ally.Leave();
    }

    internal void FarewellPartners()
    {
        if (_allies.Count == 0) return;
        foreach (int number in _allies.Keys.ToArray()) Farewell(number);
        Coop.On = false;
    }

    internal void Unrefuse(int number) => _refused.Remove(number);

    internal void MeetAt(Vector3 place)
    {
        if (_hero == null || Encloses(place)) return;
        Teleport(place + new Vector3(1.2f, 0.4f, 0.8f), true);
    }

    internal void MatchSky(byte sky, bool rains)
    {
        var weather = (Weather)(sky >> 4 & 7);
        int cats = sky >> 2 & 3;
        sky &= 3;
        if (!Enum.IsDefined((SkyType)sky) || !Enum.IsDefined(weather)) return;
        _toldWeather = weather;
        if (Visiting) (_catCalled, _catSkyCalled) = ((cats & 1) != 0, (cats & 2) != 0);
        if ((SkyType)sky != Sky) SetTimeOfDay((SkyType)sky);
        if (rains != IsRaining) Rain = rains ? RainMode.On : RainMode.Off;
    }
}
