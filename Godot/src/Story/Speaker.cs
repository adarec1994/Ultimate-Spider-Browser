using Godot;
using System;

namespace SpiderBrowser.Story;

internal partial class Speaker : AudioStreamPlayer3D
{
    private const float Sound = 340f, Eager = 0.3f, Leap = 120f;
    private static Vector3 _drift;
    private Vector3 _place, _speed, _apart;
    private int _seen;
    private float _rate = 1f, _shift = 1f, _beat = 1f;

    public float Gain { get; set; } = 1f;
    public Tone Tone { get; private set; } = Tone.Plain;
    public bool Once { get; init; }
    public Node3D? On { get; init; }
    public Func<float>? Beat { get; init; }

    public float Rate
    {
        get => _rate;
        set
        {
            _rate = Math.Clamp(value, 0.05f, 4f);
            Tune();
        }
    }

    public Speaker()
    {
        (AttenuationModel, AttenuationFilterCutoffHz) = (AttenuationModelEnum.Disabled, 20500f);
        ProcessPriority = 100;
        Mixer.Join(this);
        SetPhysicsProcess(false);
    }

    private void Tune() => PitchScale = MathF.Max(_rate * _shift * _beat, 0.0001f);

    internal static void Follow(Vector3 listener) => _drift = _drift.Lerp(listener, Eager);

    public void Play(AudioStreamWav wave, Tone tone, float pitch = 1f)
    {
        (Stream, Tone, Bus) = (wave, tone, Mixer.For(tone.Kind));
        (_beat, _apart) = (Beat?.Invoke() ?? 1f, On != null ? GlobalPosition - On.GlobalPosition : Vector3.Zero);
        (_seen, _speed, _shift, Rate) = (0, Vector3.Zero, 1f, pitch);
        SetPhysicsProcess(tone is { Placed: true, Shift: > 0f });
        if (Level()) Play();
        else Stop();
    }

    private static float Left(Node3D from, Tone tone) => !tone.Placed || from.GetViewport()?.GetCamera3D() is not { } ear ? 1f : tone.At(ear.GlobalPosition.DistanceTo(from.GlobalPosition));

    internal static bool Reaches(Node3D from, Tone tone) => Left(from, tone) > 0f;

    private bool Level()
    {
        float left = Left(this, Tone);
        VolumeLinear = MathF.Max(0.00001f, Gain * Tone.Volume * left);
        return left > 0f || Stream is AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled };
    }

    public override void _Process(double delta)
    {
        if (On != null && IsInstanceValid(On) && On.IsInsideTree()) GlobalPosition = On.GlobalPosition + _apart;
        if (Beat?.Invoke() is { } beat && beat != _beat)
        {
            _beat = beat;
            Tune();
        }
        if (Playing && !Level()) Stop();
        if (Once && !Playing) QueueFree();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Playing || delta <= 0.0 || GetViewport()?.GetCamera3D() is not { } ear) return;
        var place = GlobalPosition;
        var pace = (place - _place) / (float)delta;
        bool leapt = _seen == 0 || pace.LengthSquared() > Leap * Leap;
        _speed = leapt ? Vector3.Zero : _speed.Lerp(pace, _seen == 1 ? 1f : Eager);
        (_place, _seen) = (place, leapt ? 1 : 2);
        var way = (ear.GlobalPosition - place).Normalized();
        _shift = Math.Clamp((Sound - Tone.Shift * _drift.Dot(way)) / (Sound - Tone.Shift * _speed.Dot(way)), 0.5f, 2f);
        Tune();
    }
}
