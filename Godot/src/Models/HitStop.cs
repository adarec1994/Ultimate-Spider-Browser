using Godot;

namespace SpiderBrowser.Models;

internal sealed partial class HitStop : Node
{
    private static readonly double[] Speeds = [0.7, 0.4, 0.2, 0.1, 1.25];
    private int _left;
    internal static double Ease { get; set; } = 1.0;

    public HitStop() => ProcessMode = ProcessModeEnum.Always;

    internal void Begin() => _left = Speeds.Length;

    public override void _PhysicsProcess(double delta) => Engine.TimeScale = _left > 0 && !GetTree().Paused ? Speeds[--_left] : GetTree().Paused ? 1.0 : Ease;

    public override void _ExitTree() => Engine.TimeScale = Ease = 1.0;
}
