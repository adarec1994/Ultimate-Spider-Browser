using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Slight = 1f / 2000f;
    internal bool Visiting { get; set; }
    internal Ally? Partner { get; private set; }
    public bool PartnerShown => Partner is { Shown: true };
    public Vector3 PartnerPlace => Partner is { Alive: true } ally ? ally.Place : Vector3.Zero;
    public string PartnerName => Partner is { Alive: true } ally ? $"{ally.Role.Name}:{ally.Suit.Pack}" : "";
    private bool _refused;
    internal string MateTitle { get; set; } = "";
    internal string OwnTitle { get; set; } = "";
    internal SpiderMan? Mate => !Visiting && Partner is { Shown: true } ally ? ally.Body : null;
    internal Vector3 MateEye => Partner!.Latest.Eye;
    internal Vector3 MateLook => Partner!.Latest.Look;

    internal bool BeVisitor()
    {
        if (_hero == null || Story != null) return false;
        if (Tokens?.Racing == true) RaceInput("cancel");
        Visiting = true;
        (_webhead, _gwenSuit) = (HeroRole.Gwen, HeroCostume.Gwen[0]);
        return Role == HeroRole.Gwen ? Dress(_gwenSuit) : SwitchHero(HeroRole.Gwen, false);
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
        (pose.Here, pose.Rains, pose.Sky) = (true, IsRaining, (byte)Sky);
        (pose.Role, pose.Suit) = ((byte)Math.Max(0, Array.IndexOf(HeroRole.All, Role)), GameAssets.Hash(Worn(Role).Pack));
        (pose.Place, pose.Turn) = (stance.Origin, stance.Basis.GetRotationQuaternion());
        (pose.Posture, pose.Points, pose.Most, pose.Unhurt) = (hero.Does(), hero.HitPoints, hero.MostHitPoints, hero.Unhurt);
        (pose.Speed, pose.Ahead) = (hero.Velocity, hero.Facing);
        pose.Attack = hero.CurrentAttack is { } attack ? GameAssets.Hash(attack.Name) : 0;
        var eye = (GetViewport()?.GetCamera3D() ?? hero.Camera).GlobalTransform;
        (pose.Eye, pose.Look) = (eye.Origin, -eye.Basis.Z);
        pose.Bones = new Quaternion[rig.GetBoneCount()];
        for (int i = 0; i < pose.Bones.Length; i++)
        {
            pose.Bones[i] = rig.GetBonePoseRotation(i);
            var at = rig.GetBonePosePosition(i);
            if (at.DistanceSquaredTo(rig.GetBoneRest(i).Origin) > Slight * Slight) pose.Moves.Add(((byte)i, at));
        }
        if (hero.Web is WebStrand { Visible: true } web) pose.Web = web.Points;
        pose.Sounds.AddRange(sounds);
        return pose;
    }

    internal bool Host(byte role, uint suit)
    {
        if (role >= HeroRole.All.Length || _runtime == null || !Loaded) return false;
        var who = HeroRole.All[role];
        var worn = Array.Find(who.Suits, s => GameAssets.Hash(s.Pack) == suit) ??
            (_runtime.Mount.HashNames.TryGetValue(suit, out var pack) ? new HeroCostume(0, pack.ToUpperInvariant(), "") : HeroCostume.Default(who.Symbiote));
        if (!who.Available(_runtime)) (who, worn) = (HeroRole.Spider, HeroCostume.Default(false));
        else if (who != HeroRole.Sable && !worn.Available(_runtime))
            worn = Array.Find(who.Suits, s => s.Pack == worn.Pack + "_COSTUME" && s.Available(_runtime)) ?? HeroCostume.Default(who.Symbiote);
        if (Partner is { Alive: true } now && now.Role == who && now.Suit == worn) return true;
        if (_refused) return false;
        FarewellPartner();
        try { Partner = Ally.Create(this, _runtime, who, worn); }
        catch (Exception e)
        {
            _refused = true;
            GD.PushWarning($"[Online] Cannot show the other player as {who.Name}: {e.Message}");
            return false;
        }
        if (!Visiting)
            Partner.Body.Afar!.Struck = (blow, momentum) =>
            {
                if (Out == null) return false;
                Out.Add(News.Smite, to =>
                {
                    to.Blow(blow);
                    to.Way(momentum);
                });
                return true;
            };
        _layers.Add((Node3D)Partner.Body);
        SetCityVolume(_musicGain, _effectsGain);
        return true;
    }

    internal void FarewellPartner()
    {
        if (Partner is { Alive: true } ally) _layers.Remove((Node3D)ally.Body);
        Partner?.Leave();
        Partner = null;
        Coop.On = false;
    }

    internal void Unrefuse() => _refused = false;

    internal void MeetAt(Vector3 place)
    {
        if (_hero == null || Encloses(place)) return;
        Teleport(place + new Vector3(1.2f, 0.4f, 0.8f), true);
    }

    internal void MatchSky(byte sky, bool rains)
    {
        if (!Enum.IsDefined((SkyType)sky)) return;
        if ((SkyType)sky != Sky) SetTimeOfDay((SkyType)sky);
        if (rains != IsRaining) Rain = rains ? RainMode.On : RainMode.Off;
    }
}
