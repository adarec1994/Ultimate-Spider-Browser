using Godot;
using System;

namespace SpiderBrowser.Story;

internal partial class Speaker : AudioStreamPlayer3D
{
    public float Gain { get; set; } = 1f;
    public Tone Tone { get; private set; } = Tone.Plain;
    public bool Once { get; init; }

    public Speaker()
    {
        (AttenuationModel, AttenuationFilterCutoffHz) = (AttenuationModelEnum.Disabled, 20500f);
        ProcessPriority = 100;
        Mixer.Join(this);
    }

    public void Play(AudioStreamWav wave, Tone tone, float pitch = 1f)
    {
        (Stream, Tone, PitchScale, Bus) = (wave, tone, Math.Clamp(pitch, 0.05f, 4f), Mixer.For(tone.Kind));
        if (Level()) Play();
        else Stop();
    }

    private bool Level()
    {
        float left = !Tone.Placed || GetViewport()?.GetCamera3D() is not { } ear ? 1f : Tone.At(ear.GlobalPosition.DistanceTo(GlobalPosition));
        VolumeLinear = MathF.Max(0.00001f, Gain * Tone.Volume * left);
        return left > 0f || Stream is AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled };
    }

    public override void _Process(double delta)
    {
        if (Playing && !Level()) Stop();
        if (Once && !Playing) QueueFree();
    }
}
