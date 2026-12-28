using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Physics;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

public partial class Beetle
{
    private const uint Tells = 450, TellsLaser = 450, TellsMissile = 451, TellsFrom = 452, TellsMine = 453, TellsSmoke = 454, TellsBlades = 455, TellsSheathed = 456, TellsCharge = 457, TellsDim = 458, TellsLeft = 459, TellsRight = 460, TellsDark = 461, Told = 462;
    private const float Strays = 14f, LaserFar = 120f;

    private readonly List<Node3D> _ghosts = [];
    private Vector3 _castFrom;
    private float _dips, _shines = -1f, _shinesFor, _glowed, _drawn = -1f;

    public int Ghosts => _ghosts.FindAll(IsInstanceValid).Count;
    public bool Drawn => _drawn >= 0f;
    public bool Charged => _glow != null;
    internal bool Distant => Afar != null;

    internal Hit? Bars(Vector3 from, Vector3 to) => Ray(from, to, Afar != null ? BoxWorld.Solid | BoxWorld.Fixture : 0);

    private void Tell(uint what, Vector3 at)
    {
        if (Afar == null) Flash(what, at);
    }

    private void Learns(uint what, Vector3 at)
    {
        if (Afar == null || GetParent() is not { } world) return;
        switch (what)
        {
            case TellsLaser when _laser?.Streak is { } streak:
                world.AddChild(new Slug(Muzzle(0), at, streak, _laserArt));
                break;
            case TellsMissile when _missile?.Missile is { } shot:
                Haunts(world, new BeetleMissile(this, shot, Muzzle(0), at - Muzzle(0), null, at));
                break;
            case TellsFrom: _castFrom = at; break;
            case TellsMine or TellsSmoke when (what == TellsSmoke ? _smoke : _mine)?.Missile is { } thrown:
                Haunts(world, new BeetleDevice(this, thrown, _castFrom, at - _castFrom, what == TellsSmoke));
                break;
            case TellsBlades: Bares(true); break;
            case TellsSheathed: Bares(false); break;
            case TellsCharge:
                _glowed = 0f;
                Glows();
                break;
            case TellsDim: Dims(); break;
            case TellsLeft or TellsRight:
                _shines = 0f;
                _shinesFor = Motion.Duration(what == TellsLeft ? BeetleData.SweepsLeft : BeetleData.SweepsRight);
                var way = at - Muzzle(0);
                _dips = way.IsZeroApprox() ? 0f : MathF.Asin(Math.Clamp(way.Normalized().Y, -1f, 1f));
                break;
            case TellsDark: _shines = -1f; break;
        }
    }

    private void Haunts(Node world, Node3D ghost)
    {
        _ghosts.RemoveAll(g => !IsInstanceValid(g));
        world.AddChild(ghost);
        _ghosts.Add(ghost);
    }

    private void Lays(bool smoke, Vector3 at)
    {
        if (Afar == null) return;
        Node3D? nearest = null;
        foreach (var ghost in _ghosts)
            if (IsInstanceValid(ghost) && (ghost is BeetleDevice { Smokes: true }) == smoke && ghost.GlobalPosition.DistanceTo(at) is var far && far < (nearest?.GlobalPosition.DistanceTo(at) ?? Strays)) nearest = ghost;
        if (nearest == null) return;
        _ghosts.Remove(nearest);
        nearest.QueueFree();
    }

    internal override void Likens(float dt)
    {
        base.Likens(dt);
        if (_drawn >= 0f && (_drawn += dt) > BladeLasts + 1f) Bares(false);
        if (_glow is { } glow && IsInstanceValid(glow))
        {
            _glowed += dt;
            glow.Scale = Vector3.One * Mathf.Lerp(0.05f, 1.1f, MathF.Min(1f, _glowed / Fullest));
            if (_glowed > 6f) Dims();
        }
        if (_shines >= 0f && (_shines += dt) > _shinesFor) _shines = -1f;
        if (_shines < 0f || _guns[0] is not { } gun)
        {
            if (_beam != null) _beam.Visible = false;
            return;
        }
        var from = gun.GlobalPosition;
        Shines(from, Dipped(gun, _dips), Bars(from, from + Dipped(gun, _dips) * BeamLong) is { } wall ? wall.Position.DistanceTo(from) : BeamLong);
    }

    private void Bares(bool on)
    {
        _drawn = on ? 0f : -1f;
        foreach (var blade in _blades)
            if (blade != null) blade.Visible = blade.Emitting = on;
    }

    private Vector3 Dipped(Node3D gun, float dips)
    {
        var level = gun.GlobalBasis.X.Slide(Up);
        return (level.LengthSquared() > 1e-4f ? level.Normalized() : Onward) * MathF.Cos(dips) + Up * MathF.Sin(dips);
    }

    private void Shines(Vector3 from, Vector3 way, float far)
    {
        if (_beam == null || !IsInstanceValid(_beam))
        {
            _beam = Effects?.Beamed();
            if (_beam == null) return;
            _beam.TopLevel = true;
            AddChild(_beam);
        }
        _beam.Visible = true;
        _beam.GlobalTransform = new Transform3D(Basis.LookingAt(way, MathF.Abs(way.Y) > 0.98f ? Vector3.Right : Vector3.Up).ScaledLocal(new Vector3(1f, 1f, far)), from);
    }

    private void Glows()
    {
        Dims();
        if (Effects?.Charged() is not { } glow) return;
        glow.ProcessMode = ProcessModeEnum.Pausable;
        Visual.AddChild(glow);
        glow.Position = Vector3.Forward * 0.7f + Up * 0.25f;
        glow.Scale = Vector3.One * 0.05f;
        _glow = glow;
    }
}
