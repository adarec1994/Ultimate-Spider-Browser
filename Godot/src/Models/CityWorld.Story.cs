using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    [Export] public bool StoryMode { get; set; }
    [Export] public bool FreeRoam { get; set; }
    public bool TemporarySession { get; set; }
    public int RoamSlot { get; internal set; } = SpiderBrowser.Story.SavedGame.Roam;
    public Story.Story? Story { get; private set; }
    internal Story.Story? Echo { get; private set; }
    internal Story.Story? Tale => Story ?? Echo;
    public string EchoedMission => Echo?.MissionName ?? "";
    public string EchoedScene => Echo?.Scene ?? "";
    public string[] EchoedThings => Echo?.Things() ?? [];
    public Vector3[] EchoedMarks => Echo?.Marks() ?? [];
    public SpiderMan? Hero => ActiveHero;
    internal Story.SavedGame? Resume { get; set; }
    internal string Named { get; set; } = "";

    internal string HeroPack { get; private set; } = "ULTIMATE_SPIDERMAN";
    internal Texture2D? Picture(string name) => _cityAssets is { } assets && GameAssets.Hash(name) is var hash &&
        assets.Find(6, hash) is { } entry ? assets.Texture(entry) : null;
    private int _swingLevel, _gaugeLevel;

    internal int SwingLevel
    {
        get => _swingLevel;
        set
        {
            _swingLevel = Math.Clamp(value, 0, 3);
            if (_hero != null) _hero.Swing.SpeedLevel = _swingLevel;
        }
    }

    private bool TellsStory => StoryMode && !Engine.IsEditorHint();

    private void BuildStory(GameAssets assets)
    {
        if (!TellsStory || _hero == null || Visiting) return;
        try { Story = SpiderBrowser.Story.Story.Create(this, assets); }
        catch (Exception e)
        {
            GD.PushWarning($"[Story] The scripts cannot run: {e.Message}");
            return;
        }
        if (Story == null) return;
        AddChild(Story);
        _layers.Add(Story);
        if (Tokens != null) Tokens.Script = Story;
        Story.Roams = FreeRoam;
        Story.Begin(Resume ?? (FreeRoam && !TemporarySession ? SpiderBrowser.Story.SavedGame.Load(RoamSlot) : null));
        Resume = null;
        Tokens?.Bind(_hero);
    }

    internal void Restart(Story.SavedGame? saved, bool roams = false, int slot = SpiderBrowser.Story.SavedGame.Roam, bool stays = false)
    {
        if (Story == null || _hero == null) return;
        bool playing = Story.Playing;
        Story.KeepRoam();
        (Story.Roams, FreeRoam, RoamSlot) = (roams, roams, slot);
        Story.SetPlaying(false);
        Tokens?.Quiet();
        if (stays)
        {
            Story.Begin(saved, true);
            if (playing) Story.SetPlaying(true);
            return;
        }
        _spiderSuit = HeroCostume.Default(false);
        _venomSuit = HeroCostume.Default(true);
        (_gwenSuit, _milesSuit, _girlSuit) = (HeroCostume.Gwen[0], HeroCostume.Miles[0], HeroCostume.Girl[0]);
        (_webhead, _fiend) = (HeroRole.Spider, HeroRole.Venom);
        Story.Begin(saved);
        Become("ULTIMATE_SPIDERMAN");
        _hero.Respawn();
        if (playing) Story.SetPlaying(true);
    }

    internal void Become(string name)
    {
        string pack = name.ToUpperInvariant();
        bool venom = pack.StartsWith("VENOM", StringComparison.Ordinal);
        if (_hero == null || _runtime == null) return;
        var costume = HeroCostume.Spider.Concat(HeroCostume.Venom).FirstOrDefault(c => c.Pack == pack) ?? new HeroCostume(0, pack, "");
        if (!costume.Available(_runtime))
        {
            var spare = HeroCostume.Spider.FirstOrDefault(c => c.Pack == pack + "_COSTUME" && c.Available(_runtime));
            if (spare == null && !venom) GD.Print($"[Story] There is no {pack} to dress as.");
            costume = spare ?? HeroCostume.Default(venom);
        }
        var role = venom ? costume == HeroCostume.Default(true) && (!Cast || !LeadsMission || _fiend.Massive) ? _fiend : HeroRole.Venom : costume == HeroCostume.Default(false) ? _webhead : HeroRole.Spider;
        if (role == HeroRole.Venom) _venomSuit = costume;
        else if (role == HeroRole.Spider) _spiderSuit = costume;
        HeroPack = pack;
        if (role != Role)
        {
            if (!SwitchHero(role, true)) return;
        }
        else if (role == HeroRole.Venom || role == HeroRole.Spider)
        {
            try { costume.Dress(_runtime, Rig(_hero)); }
            catch (Exception e) { GD.PushWarning($"[Story] {pack}: {e.Message}"); }
        }
        _hero.Swing.SpeedLevel = _swingLevel;
    }

    internal void Pace(float pace)
    {
        if (_hero is { } hero) hero.Pace = pace;
    }

    internal void Teleport(Vector3 hips, bool ground)
    {
        if (_hero is not { } hero || Story is { Stays: true }) return;
        if (!Visiting && Story is not { Missions.Active: true } && hero.GlobalPosition.DistanceTo(hips) > Along) Out?.Add(Online.News.Bring, to => Online.Wire.Point(to, hips));
        var facing = hero.Facing;
        bool frozen = hero.Frozen;
        hero.Respawn();
        hero.Turned(facing.Slide(Vector3.Up).IsZeroApprox() ? Vector3.Forward : facing.Slide(Vector3.Up).Normalized());
        hero.Frozen = frozen;
        var feet = hips - hero.RootOffset;
        if (ground && hero.Ray(hips + Vector3.Up, hips + Vector3.Down * 60f) is { } floor) feet.Y = MathF.Max(feet.Y, floor.Position.Y + 0.02f);
        else if (hero.Ray(hips + Vector3.Up * 0.2f, feet + Vector3.Down * 0.6f) is { } near) feet.Y = near.Position.Y + 0.02f;
        hero.GlobalPosition = feet;
        hero.ResetPhysicsInterpolation();
        hero.SwingIn();
    }

    internal void ShowHealth(int level)
    {
        _gaugeLevel = level;
        if (level is >= 0 and <= 3) HealthUpgrades = level;
        if (_playing) Hud?.Follow(level < 0 ? null : _hero, Math.Max(level, 0));
    }
}
