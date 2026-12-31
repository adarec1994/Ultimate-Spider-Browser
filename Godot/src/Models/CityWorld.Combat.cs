using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private static readonly float[] Stamina = [100f, 133f, 166f, 200f];
    private static readonly Vector3 PetersHouse = new(-1280f, 17.8f, -788f), DailyBugle = new(128f, 106f, 353f),
        Esu = new(237f, 6f, -1222.5f), CentralPark = new(103f, -6.8f, -254.6f);

    [Export(PropertyHint.Range, "0,3,1")] public int HealthUpgrades { get; set; }
    public bool Ragdolls { get => Physics.Ragdolls.On; set => Physics.Ragdolls.On = value; }
    [Export] public bool VenomHungers { get; set; } = true;
    public CombatHud? Hud { get; private set; }
    public OverheadMap? Map { get; private set; }
    private Neighborhoods? _neighborhoods;
    private SpiderMan? _followed;

    private HitStop? _stop;

    internal void Ease(double pace)
    {
        if (_stop == null) AddChild(_stop = new HitStop { Name = "HitStop" });
        HitStop.Ease = pace;
    }

    internal void Jolt()
    {
        if (_stop == null) AddChild(_stop = new HitStop { Name = "HitStop" });
        _stop.Begin();
    }

    private void FollowHero(bool playing)
    {
        if (_hero == null || _runtime == null) return;
        Hud ??= CombatHud.Attach(this, _runtime);
        Map ??= OverheadMap.Attach(this, Hud);
        _neighborhoods ??= Neighborhoods.Load(_runtime);
        if (_followed != _hero)
        {
            _followed = _hero;
            if (!_hero.KeepsHealth) _hero.SetMostHitPoints(Stamina[Math.Clamp(HealthUpgrades, 0, 3)]);
            var hero = _hero;
            hero.Beaten += Fall;
            if (Story == null) Hud.Clear();
        }
        Hud.Follow(playing && _gaugeLevel >= 0 ? _hero : null, Math.Max(_gaugeLevel, HealthUpgrades));
    }

    private void HeroDeath(SpiderMan hero)
    {
        bool Gone() => !IsInstanceValid(hero) || hero != _hero;
        var wait = hero.CreateTween();
        wait.TweenInterval(3.0);
        wait.TweenCallback(Callable.From(() =>
        {
            if (Gone()) return;
            Hud!.Hush();
            Hud.Ask(Hud.Words(509, "FAILURE!"), Paired ? "BOTH HEROES WERE DEFEATED!" : hero.Huge ? Hud.Words(746, "VENOM WAS DEFEATED!") : HeroRole.Of(hero) is var role && role != HeroRole.Spider ? role.Title + " WAS DEFEATED!" : Hud.Words(745, "SPIDER-MAN WAS DEFEATED!"), () => HandleRespawn(hero));
        }));

        void HandleRespawn(SpiderMan body)
        {
            if (Gone()) return;
            Hud!.Fade(true, 1f);
            var dark = body.CreateTween();
            dark.TweenInterval(1.0);
            dark.TweenCallback(Callable.From(() =>
            {
                if (Gone()) return;
                Life?.EndChase();
                body.Health.Refill(body.Health.Most);
                GoToMyNeighborhood(body);
                WakeMate();
                Hud.Fade(false, 1f);
            }));
        }
    }

    private void GoToMyNeighborhood(SpiderMan hero)
    {
        var place = hero.Huge ? CentralPark : _neighborhoods?.At(GameSpace.ToGodot(hero.GlobalPosition)) switch
        {
            Neighborhood.Uptown => Esu,
            Neighborhood.Midtown or Neighborhood.Downtown => DailyBugle,
            _ => PetersHouse
        };
        hero.Respawn();
        if (Footing(hero, GameSpace.ToGodot(place)) is not { } ground) return;
        hero.GlobalPosition = ground;
        hero.ResetPhysicsInterpolation();
    }

    private static Vector3? Footing(SpiderMan hero, Vector3 spot)
    {
        for (int step = 0; step < 6; ++step)
        {
            var above = spot + new Vector3(0.05f, 1.5f, -step);
            if (hero.Ray(above, above + Vector3.Down * 60f) is not { } ground) continue;
            return new Vector3(above.X, MathF.Max(spot.Y - hero.RootOffset.Y, ground.Position.Y + 0.02f), above.Z);
        }
        return null;
    }
}
