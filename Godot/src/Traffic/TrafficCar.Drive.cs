using Godot;
using System;

namespace SpiderBrowser.Traffic;

internal sealed partial class TrafficCar
{
    private const float Cruise = 20f, TurnSpeed = 15f, MaxSteer = 0.69813174f, HeroCone = 0.34906587f;
    private float _steer;
    private Vector3 _drift;
    public float Pitch { get; private set; }
    public float Roll { get; private set; }
    public float SteerAngle => _steer * MaxSteer;
    public float Travelled { get; private set; }
    public bool HeroInWay { get; private set; }

    internal static float Angle(Vector3 from, Vector3 to) =>
        MathF.Atan2(from.Z * to.X - from.X * to.Z, from.X * to.X + from.Z * to.Z);

    private bool HeroAhead()
    {
        if (world.Hero is not { } hero) return false;
        var to = hero - Position;
        float reach = 8f * Math.Max(1f, Speed * 0.1f);
        if (Lane.Flat(to) > reach * reach) return false;
        to.Y *= 0.5f;
        return to.Normalized().Dot(Forward) > MathF.Cos(HeroCone);
    }

    private void Watch(TrafficCar other, ref bool stop, ref bool slow)
    {
        float scale = world.Chasing && Driver == Driver.Ambient && State != Drive.Yielding ? 3f : 1.5f;
        if (!Visible) scale *= 2f;
        float reach = ((Radius + other.Radius) * scale + _gap) * Math.Max(1f, Speed * 0.2f);
        float distance = Lane.Flat(other.Position - Position);
        if (distance <= reach * reach) stop = true;
        else if (distance <= 4f * reach * reach) slow = true;
    }

    private void Steer(float dt)
    {
        bool turning = State is Drive.TurningOut or Drive.TurningIn;
        bool stop = false, slow = false;
        TrafficCar? blocker = null;
        bool chase = Driver != Driver.Ambient;
        if (chase)
        {
            ClearTheWay();
            RamPeople(dt);
        }
        else if (Chaser != null) PullOver();
        HeroInWay = !chase && HeroAhead();
        if (HeroInWay || (!chase && _held == null && world.DangerAt(this))) stop = true;
        else
        {
            var leader = Ahead();
            if (leader != null)
            {
                Watch(leader, ref stop, ref slow);
                if (stop || slow) blocker = leader;
            }
            if (!stop && turning && NextLane is { Cars.Count: > 0 } exit && exit.Cars[^1] is var last &&
                last != this && last != leader)
            {
                Watch(last, ref stop, ref slow);
                if (stop || slow) blocker = last;
            }
        }
        if (turning && !HeroInWay && stop && blocker is { Speed: < 1e-4f }) (stop, slow) = (false, true);

        var lane = Lane!;
        var nose = Position + Forward * 2f;
        float distance = MathF.Sqrt(Lane.Flat(nose - Target));
        bool straight = _arrived;
        if (_arrived) stop = true;
        float scale = _temper;
        KeepDistance(nose, ref scale, ref stop);
        float reach = WheelBase * WheelBase * WheelBase * Math.Max(1f, scale) * 0.030517576f;
        float desired = scale * Cruise;
        if (State == Drive.TurningOut && Turn != 2) desired = scale * TurnSpeed;
        if (!turning && State != Drive.ChangingLane && !lane.Slow && lane.Nodes.Length <= 2)
        {
            if (distance < 3f * reach) _arrived = true;
            if (distance < 5f * reach) straight = true;
        }
        else if (distance < 1.5f * reach) _arrived = true;
        if (lane.Slow) desired *= 0.65f;
        if (!turning && State != Drive.ChangingLane) CheckArrival(nose);

        float brake = Driver == Driver.Getaway ? -0.5f : -0.33f, room = 10f * Math.Max(1f, Speed * 0.2f);
        if (State is Drive.Following or Drive.Entering)
        {
            if (Turn == 0 && !Trails) PlanTurn();
            if (distance < room && chase)
            {
                if (Turn != 2) desired *= 0.75f;
            }
            else if (distance < room)
            {
                if (Index < lane.Nodes.Length - 1) desired *= lane.Slow ? 0.5f : 0.75f;
                else
                {
                    var light = lane.End is { } arm ? world.Signals.For(arm.Slot) : Light.Green;
                    if (light != Light.Green)
                    {
                        desired *= 0.25f;
                        if (distance < 0.5f * room) brake = -0.66f;
                        if (distance < 0.25f * room && Speed > 10f) brake = -1f;
                    }
                    else desired *= Turn == 2 ? 0.75f : 0.5f;
                }
            }
        }
        if (stop)
        {
            desired = 0f;
            brake = HeroInWay ? -1f : -0.5f;
        }
        else if (slow)
        {
            desired = 2f * scale;
            brake = -0.5f;
        }
        if (State is Drive.Stopping or Drive.Waiting) desired = 0f;
        if (chase) desired *= 1.33f;
        if ((Halted && Speed < 0.1f) || (Speed < 0.25f && desired < 0.25f && !Halted))
        {
            Speed = Skid = 0f;
            Brake = 0f;
            _drift = Vector3.Zero;
            return;
        }

        float nudge = Math.Abs(Speed) < 1f ? 0.1f : 0f, throttle = 0f, wanted = (desired - Speed) * 0.1f;
        if (Speed < desired) throttle = Math.Min(Math.Max(nudge, wanted), Driver == Driver.Getaway ? 0.5f : 0.33f);
        else if (Speed > desired) throttle = Math.Max(Math.Min(wanted, -nudge), scale * brake);

        float angle = Angle(Forward, Target - nose), size = Math.Abs(angle);
        if (size < (10f - Math.Clamp(distance / 3f, 0f, 10f)) * 0.017453292f) size = 0f;
        float turn = 0f;
        if (size > 2.3561945f && distance < 15f)
        {
            _arrived = true;
            if (Speed > 1e-4f) throttle = -1f;
        }
        else if (size >= (State == Drive.TurningIn ? 0f : 0.017453292f)) turn = size * 1.9098593f;
        if (straight) turn = 0f;
        turn = Math.Clamp(turn * MathF.Sign(angle), -1f, 1f);
        _steer = Mathf.MoveToward(_steer, turn, 7.5f * dt);
        float wheel = SwerveSteer(_steer);
        if (State == Drive.Crippled) (throttle, wheel) = (-1f, Speed <= 1f ? 0f : _swerveSide);
        else if (State == Drive.PulledUp) (throttle, wheel) = (-0.5f, 0f);
        _steer = wheel;
        Move(dt, throttle);
    }

    private void Move(float dt, float throttle)
    {
        float before = Speed;
        if (throttle > 0.05f) Speed = Math.Min(Speed + (Speed > -1f ? 30f : 37.5f) * dt * throttle, 50f);
        else if (throttle < -0.05f) Speed = Math.Max(Speed + 37.5f * dt * throttle, -50f);
        if (before > 0f && Speed < 0f) Speed = 0f;

        Brake = Math.Max(0f, -throttle);
        float pitch = MathF.Truncate((before - Speed) / (dt * 30f) * 10f) * 0.1f * 0.08726647f;
        float roll = MathF.Truncate(Speed * 0.02f * 10f * _steer * 2f) * 0.1f * 0.2617994f;
        Pitch = Mathf.MoveToward(Pitch, pitch, 0.3926991f * dt);
        Roll = Mathf.MoveToward(Roll, roll, 0.6544985f * dt);

        var step = Forward * (Speed * dt);
        Skid = 0f;
        if (Math.Abs(Speed) > 1f)
        {
            float slide = _steer * _steer * WheelBase * Speed * 0.02f;
            float slip = Math.Clamp(1f - slide, 0f, 1f) * 0.95f;
            Skid = Math.Max(slide, Brake > 0.75f ? (Brake - 0.75f) * 4f : 0f);
            step = step * slip + _drift * (1f - slip);
            Speed = step.Dot(Forward) / dt;
        }
        _drift = step;
        Travelled += Speed * dt;
        var position = Position + step;
        position.Y = Mathf.MoveToward(position.Y, Height(position), Math.Max(1f, Math.Abs(Speed) * 0.35f) * dt);
        Position = position;

        float yaw = MathF.Tan(_steer * MaxSteer) * Speed / WheelBase * dt;
        (float sin, float cos) = MathF.SinCos(yaw);
        Forward = new Vector3(Forward.X * cos + Forward.Z * sin, 0f, Forward.Z * cos - Forward.X * sin).Normalized();
    }

    private float Height(Vector3 position)
    {
        if (Lane is not { } lane) return position.Y;
        if (lane.Uneven && world.Ground(position) is { } ground) return ground + 0.92f;
        return State is Drive.TurningOut or Drive.TurningIn ? Target.Y
            : RoadGraph.Nearest(lane, position, out _).Y;
    }
}
