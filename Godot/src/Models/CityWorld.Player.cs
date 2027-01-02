using Godot;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    [Export] public bool PlayAsSpiderMan { get; set; } = true;
    [Export(PropertyHint.Enum, "SpiderMan,Venom,SpiderGwen,MilesMorales,SpiderGirl,SilverSable,HumanTorch,Carnage,Rhino,Wolverine,Beetle,GreenGoblin,Electro,Boomerang,Shocker,ShieldAgent,PoliceOfficer,MercGunner,MercShotgun,MercGrenadier,MercRifle,MeiHuaThug,MeiHuaLieutenant,MeiHuaBoss,HighRollerThug,HighRollerLieutenant,HighRollerBoss")] public string StartAs { get; set; } = "SpiderMan";
    [Export] public bool AllCharacters { get; set; } = true;
    private SpiderMan? _hero;
    internal bool IsVenom => _hero is { Huge: true };
    private HeroRole _webhead = HeroRole.Spider, _fiend = HeroRole.Venom;
    internal HeroRole Role => _hero is { } hero ? HeroRole.Of(hero) : _webhead;
    internal HeroRole[] Roles => _runtime is { } assets ? Array.FindAll(HeroRole.All, r => r.Available(assets) && Free(r) && Open(r)) : [];
    private bool Free(HeroRole role) => !role.Roams || Story == null || Story.Finished;
    public string[] Roster => Array.ConvertAll(Roles, r => r.Name);
    public string HeroName => Role.Name;
    public string HeroTitle(string name) => HeroRole.Named(name)?.Title ?? "";
    public Texture2D? HeroPortrait(string name) => HeroRole.Named(name) is not { } role ? null
        : role.Guest ? GuestFigure.Portrait(role.Figure) : role == HeroRole.Octopus ? GuestFigure.Portrait(OctopusData.Figure) : Picture(role.Icon);
    public bool ChooseHero(string name) => HeroRole.Named(name) is { } role && ChooseHero(role);
    public bool ChooseHero(string name, int suit) => HeroRole.Named(name) is { } role && suit >= 0 && suit < role.Suits.Length && ChooseHero(role, role.Suits[suit]);
    internal bool Unlocked => Story == null || Story.Finished || AllCharacters && OS.HasFeature("editor");
    internal bool CanSwitchHero => _playing && _hero is { Down: false } && Tokens?.Racing != true && !(Visiting && Hud?.Darkens == true) && (Story == null || Story.CanSwitch);
    private bool _playing;
    private HeroCostume _spiderSuit = HeroCostume.Default(false), _venomSuit = HeroCostume.Default(true), _gwenSuit = HeroCostume.Gwen[0], _milesSuit = HeroCostume.Miles[0], _girlSuit = HeroCostume.Girl[0];

    private readonly Dictionary<HeroRole, HeroCostume> _roamSuits = [];

    internal HeroCostume Worn(HeroRole role) => role.Changes ? _roamSuits.GetValueOrDefault(role, role.Suits[0]) : role == HeroRole.Carnage || role.Massive ? HeroCostume.Default(true) : role.Symbiote ? _venomSuit : role == HeroRole.Spider ? _spiderSuit : role == HeroRole.Gwen ? _gwenSuit : role == HeroRole.Miles ? _milesSuit : role == HeroRole.Girl ? _girlSuit : HeroCostume.Default(false);
    internal HeroCostume[] Wardrobe(HeroRole role) => Array.FindAll(role.Suits, s => s.Available(_runtime!) && (Story == null || role != HeroRole.Spider || Story.Owns(s)));

    private static Skeleton3D Rig(SpiderMan hero) => hero.GetNode<Skeleton3D>("Visual/Skeleton3D");

    private void RestoreCostume(SpiderMan hero)
    {
        var role = HeroRole.Of(hero);
        if (role.Changes) hero.Clothe(_runtime!, Worn(role));
        if (role.Roams) return;
        if (role.Guest)
        {
            Worn(role).Dress(_runtime!, Rig(hero));
            return;
        }
        var costume = role.Symbiote ? _venomSuit : _spiderSuit;
        if (costume != HeroCostume.Default(role.Symbiote))
            costume.Dress(_runtime!, Rig(hero));
    }

    private HeroRole StartingRole()
    {
        var role = HeroRole.Named(StartAs) ?? HeroRole.Spider;
        return role.Roams && TellsStory ? HeroRole.Spider : role;
    }

    private CharacterAnimations.Pending? PreparePlayer()
    {
        if (Engine.IsEditorHint() || _runtime == null || !BuildCollision || !PlayAsSpiderMan) return null;
        var role = StartingRole();
        return role == HeroRole.Sable || role.Massive ? null : _runtime.PrepareHero(role == HeroRole.Carnage || role == HeroRole.Wolverine || role == HeroRole.Beetle || role == HeroRole.Electro || role == HeroRole.Boomerang || role == HeroRole.Shocker || role == HeroRole.Agent || role == HeroRole.Officer || role.Hired || role.Ganged || role == HeroRole.Torch || role == HeroRole.Octopus ? HeroRole.Spider.Pack : role.Pack);
    }

    private void BuildPlayer()
    {
        if (Engine.IsEditorHint() || _runtime == null || !BuildCollision || !PlayAsSpiderMan) return;
        try
        {
            var spawn = GetNode<Marker3D>("HeroSpawn").Position;
            var first = StartingRole();
            try { _hero = HeroData.Create(_runtime, first); }
            catch (Exception e) when (first != HeroRole.Spider)
            {
                GD.PushWarning($"[{first.Name}] {e.Message} Falling back to Spider-Man.");
                _hero = HeroData.Create(_runtime, first = HeroRole.Spider);
            }
            if (first.Symbiote) _fiend = first;
            else _webhead = first;
            RestoreCostume(_hero);
            _hero.Position = spawn;
            _hero.ProcessMode = ProcessModeEnum.Disabled;
            _hero.Visible = false;
            AddChild(_hero);
            Tokens?.Bind(_hero);
        }
        catch (Exception e)
        {
            _hero?.Free();
            _hero = null;
            GD.PushWarning($"[Player] Opening the city with the free camera. {e.Message}");
        }
    }

    internal void EnterPlay()
    {
        if (_hero != null) SetPlayerMode(true);
        StartCityAudio();
    }

    internal void ResumePlay()
    {
        if (_playing) _hero?.CaptureMouse();
    }

    public void Play() => SetPlayerMode(true);

    private void SetPlayerMode(bool enabled)
    {
        if (_hero == null) return;
        _playing = enabled;
        Tokens?.SetPlaying(enabled);
        Story?.SetPlaying(enabled);
        var fly = GetNode<Camera3D>("FlyCamera");
        if (enabled && GetNodeOrNull<Node>("Walker") != null) fly.Call("_toggle_walk");
        fly.ProcessMode = enabled ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        _hero.ProcessMode = enabled ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        _hero.Visible = enabled;
        _hero.SetPlaying(enabled);
        FollowHero(enabled);
        if (!enabled)
        {
            var follow = _hero.GetNode<Camera3D>("FollowCamera");
            fly.GlobalTransform = follow.GlobalTransform;
            fly.MakeCurrent();
        }
    }

    internal bool ChooseHero(HeroRole role, HeroCostume? suit = null)
    {
        if (!CanSwitchHero || !role.Available(_runtime!) || !Free(role) || !Open(role)) return false;
        suit ??= Worn(role);
        if (role == Role && suit == Worn(role)) return false;
        var before = (_webhead, _fiend, _spiderSuit, _venomSuit, _gwenSuit, _milesSuit, _girlSuit);
        if (role.Symbiote) _fiend = role;
        else _webhead = role;
        if (role == HeroRole.Gwen) _gwenSuit = suit;
        if (role == HeroRole.Miles) _milesSuit = suit;
        if (role == HeroRole.Girl) _girlSuit = suit;
        var wore = Worn(role);
        if (role.Changes) _roamSuits[role] = suit;
        bool done;
        if ((role.Guest || role.Changes) && role == Role) done = Dress(suit);
        else if (Story != null) done = Story.Choose(role.Symbiote, role.Guest || role.Changes ? HeroCostume.Default(false).Pack : suit.Pack);
        else
        {
            if (role == HeroRole.Venom) _venomSuit = suit;
            else if (role == HeroRole.Spider) _spiderSuit = suit;
            done = role != Role ? SwitchHero(role, false) : Dress(suit);
        }
        if (!done && role.Changes) _roamSuits[role] = wore;
        if (!done) (_webhead, _fiend, _spiderSuit, _venomSuit, _gwenSuit, _milesSuit, _girlSuit) = before;
        return done;
    }

    private bool Dress(HeroCostume suit)
    {
        try
        {
            if (Role.Changes) _hero!.Clothe(_runtime!, suit);
            else suit.Dress(_runtime!, Rig(_hero!));
        }
        catch (Exception e)
        {
            GD.PushWarning($"[Player] {suit.Pack}: {e.Message}");
            return false;
        }
        return true;
    }

    private bool SwitchHero(HeroRole role, bool scripted)
    {
        if (_runtime == null || _hero == null) return false;
        var previous = _hero;
        SpiderMan? next = null;
        try
        {
            next = HeroData.Create(_runtime, role);
            RestoreCostume(next);
            next.ProcessMode = ProcessModeEnum.Disabled;
            next.Visible = false;
            next.Position = GetNode<Marker3D>("HeroSpawn").Position;
            AddChild(next);
            if (!next.IsNodeReady() || next.Rig == null)
                throw new InvalidOperationException("The replacement character did not initialize.");
            next.Position = previous.Position;
            next.Velocity = previous.Velocity;
            (next.Facing, next.Yaw, next.Pitch, next.Wall) = (previous.Facing, previous.Yaw, previous.Pitch, previous.Wall);
            next.ResetPhysicsInterpolation();
        }
        catch (Exception e)
        {
            next?.QueueFree();
            GD.PushWarning($"[Player] Could not switch characters. {e.Message}");
            return false;
        }
        previous.ProcessMode = ProcessModeEnum.Disabled;
        previous.Visible = false;
        previous.QueueFree();
        if (Visiting) next.SetHitPoints(next.MostHitPoints * Math.Clamp(previous.HitPoints / MathF.Max(1f, previous.MostHitPoints), 0f, 1f));
        _hero = next;
        next.Frozen = previous.Frozen;
        if (Story != null || Visiting && _might != null) next.Swing.SpeedLevel = _swingLevel;
        Tokens?.Bind(next);
        if (_playing || !scripted) SetPlayerMode(true);
        SetCityVolume(_musicGain, _effectsGain);
        return true;
    }
}
