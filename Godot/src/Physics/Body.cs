using Godot;
using System;

namespace SpiderBrowser.Physics;

internal sealed class Body(float mass, float inertia, float grip)
{
    private const float TopSpin = 1000f, Gravity = 9.8f;
    public float Mass => mass;
    public float Grip => grip;
    public readonly float Light = 1f / mass, Loose = 1f / inertia;
    public Basis Turn = Basis.Identity;
    public Vector3 Place, Speed, Spin, LastSpeed, LastSpin;
    public Basis NextTurn = Basis.Identity;
    public Vector3 NextPlace;
    public Vector3 Push, Twist;
    public float Weight = 1f;
    public bool Still { get; private set; }
    private float _calm;
    private int _turns;
    internal Vector3 Give, Veer;

    public Vector3 Out(Vector3 local) => Turn * local;

    internal static Basis Spun(Vector3 spin, float dt)
    {
        float rate = spin.Length();
        return rate < 1e-5f ? Basis.Identity : new Basis(spin / rate, rate * dt);
    }

    internal void Begin(float dt)
    {
        if (Spin.LengthSquared() > TopSpin * TopSpin) Twist += Spin * ((TopSpin / Spin.Length() - 1f) * inertia);
        Push = Push / dt + Vector3.Down * (Weight * mass * Gravity);
        Twist /= dt;
        NextPlace = Place + dt * (Speed + dt * Light * Push);
        NextTurn = Spun(Spin, dt) * Turn;
    }

    internal void Drive(float dt)
    {
        (LastSpeed, LastSpin) = (Speed, Spin);
        Speed += dt * Light * Push;
        Spin += dt * Loose * Twist;
        Give = Veer = Vector3.Zero;
    }

    internal void Move(float dt)
    {
        Speed += Give;
        Spin += Veer;
        Place += dt * Speed;
        Turn = Spun(Spin, dt) * Turn;
        if (++_turns > 5)
        {
            _turns = 0;
            Turn = Turn.Orthonormalized();
        }
        Push = Twist = Vector3.Zero;
        if (Speed.LengthSquared() + Spin.LengthSquared() > 0.1225f)
        {
            Still = false;
            _calm = 0f;
        }
        else if (!Still) Still = (_calm += dt) >= 0.5f;
    }
}
