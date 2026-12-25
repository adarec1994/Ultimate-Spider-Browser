using Godot;
using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    [Export] public bool PlayAsSpiderMan { get; set; } = true;
    [Export] public bool StartAsVenom { get; set; }
    private SpiderMan? _hero;
    internal bool IsVenom => _hero is Venom;
    private HeroRole _webhead = HeroRole.Spider;
    internal HeroRole Role => _hero is { } hero ? HeroRole.Of(hero) : _webhead;
    internal HeroRole[] Roles => _runtime is { } assets ? Array.FindAll(HeroRole.All, r => r.Available(assets)) : [];
    internal HeroRole NextRole => Roles is { Length: > 0 } roles ? roles[(Array.IndexOf(roles, Role) + 1) % roles.Length] : Role;
    public string[] Roster => Array.ConvertAll(Roles, r => r.Name);
    public string HeroName => Role.Name;
    public string HeroTitle(string name) => HeroRole.Named(name)?.Title ?? "";
    public Texture2D? HeroPortrait(string name) => HeroRole.Named(name) is not { } role ? null
        : role.Guest ? GuestFigure.Portrait(role.Figure) : Picture(role.Symbiote ? "U_I_BIG_VENOM" : "U_I_BIG_SPIDEY");
    public bool ChooseHero(string name) => HeroRole.Named(name) is { } role && ChooseHero(role);
    internal bool CanSwitchHero => _playing && _hero != null && Tokens?.Racing != true && (Story == null || Story.CanSwitch);
    private bool _playing;
    private HeroCostume _spiderSuit = HeroCostume.Default(false), _venomSuit = HeroCostume.Default(true);

    internal bool CanDress => _playing && _hero != null && _runtime != null && !Role.Guest;
    internal HeroCostume Equipped => IsVenom ? _venomSuit : _spiderSuit;
    internal HeroCostume[] Costumes => (IsVenom ? HeroCostume.Venom : HeroCostume.Spider)
        .Where(s => s.Available(_runtime!)).ToArray();

    private static Skeleton3D Rig(SpiderMan hero) => hero.GetNode<Skeleton3D>("Visual/Skeleton3D");

    private void RestoreCostume(SpiderMan hero)
    {
        var role = HeroRole.Of(hero);
        if (role.Guest)
        {
            GuestFigure.Dress(_runtime!, Rig(hero), role.Figure, role.Name);
            return;
        }
        var costume = role.Symbiote ? _venomSuit : _spiderSuit;
        if (costume != HeroCostume.Default(role.Symbiote))
            costume.Dress(_runtime!, Rig(hero));
    }

    internal void PreparePreview(Node3D stage)
    {
        var rig = (Skeleton3D)Rig(_hero!).Duplicate();
        stage.AddChild(rig);
        var player = new AnimationPlayer();
        stage.AddChild(player);
        var live = _hero!.GetNode<AnimationPlayer>("Visual/AnimationPlayer");
        player.AddAnimationLibrary("", live.GetAnimationLibrary(""));
        player.Play(IsVenom ? "venidl" : "usmidl");
        player.Advance(0);
    }

    internal void PreviewCostume(HeroCostume costume, Skeleton3D rig)
        => costume.Dress(_runtime!, rig);

    internal void EquipCostume(HeroCostume costume, Skeleton3D preview)
    {
        var source = preview.GetNode<MeshInstance3D>("Geometry");
        var target = Rig(_hero!).GetNode<MeshInstance3D>("Geometry");
        target.Mesh = source.Mesh;
        target.Skin = source.Skin;
        if (IsVenom) _venomSuit = costume;
        else _spiderSuit = costume;
    }

    private void BuildPlayer()
    {
        if (Engine.IsEditorHint() || _runtime == null || !BuildCollision || !PlayAsSpiderMan) return;
        try
        {
            var spawn = GetNode<Marker3D>("HeroSpawn").Position;
            try { _hero = HeroData.Create(_runtime, StartAsVenom ? HeroRole.Venom : _webhead); }
            catch (Exception e) when (StartAsVenom)
            {
                GD.PushWarning($"[Venom] {e.Message} Falling back to Spider-Man.");
                _hero = HeroData.Create(_runtime, HeroRole.Spider);
            }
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

    internal bool SwitchHero() => ChooseHero(NextRole);

    internal bool ChooseHero(HeroRole role)
    {
        if (!CanSwitchHero || role == Role || !role.Available(_runtime!)) return false;
        if (!role.Symbiote) _webhead = role;
        return Story != null && role.Symbiote != IsVenom ? Story.ToggleHero() : SwitchHero(role, false);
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
        _hero = next;
        next.Frozen = previous.Frozen;
        if (Story != null) next.Swing.SpeedLevel = _swingLevel;
        Tokens?.Bind(next);
        if (_playing || !scripted) SetPlayerMode(true);
        SetCityVolume(_musicGain, _effectsGain);
        return true;
    }

    public override void _Input(InputEvent input)
    {
        if (Engine.IsEditorHint() || !Loaded || _hero == null || GetTree().Paused) return;
        if (input is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 } && SwitchHero())
            GetViewport().SetInputAsHandled();
        else if (input is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Tab })
        {
            SetPlayerMode(!_playing);
            GetViewport().SetInputAsHandled();
        }
        else if (StartTrouble(input)) GetViewport().SetInputAsHandled();
    }
}
