using Godot;
using System;

namespace SpiderBrowser.Frontend;

public partial class FpsCounter : CanvasLayer
{
    private const float LogEvery = 5f;
    private int _shown = -1;
    private double _wait = LogEvery;
    private Rid _measured;
    private Label _label = null!;

    internal Viewport? World { get; set; }

    public override void _Ready()
    {
        _label = GetNode<Label>("Text");
        GetViewport().SizeChanged += Fit;
        Fit();
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Fit;

    private void Fit()
    {
        var screen = GetViewport().GetVisibleRect().Size;
        float zoom = Math.Max(0.001f, Math.Min(screen.X / 640f, screen.Y / 480f));
        _label.Scale = Vector2.One * zoom;
        _label.Position = new Vector2(screen.X - (_label.Size.X + 10f) * zoom, 8f * zoom);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        int now = (int)Engine.GetFramesPerSecond();
        if (now != _shown)
        {
            _shown = now;
            _label.Text = $"{now} FPS";
        }
        var view = (IsInstanceValid(World) ? World! : GetViewport()).GetViewportRid();
        if (_measured != view) RenderingServer.ViewportSetMeasureRenderTime(_measured = view, true);
        if ((_wait -= delta) > 0) return;
        _wait = LogEvery;
        static double Read(Performance.Monitor what) => Performance.GetMonitor(what);
        GD.Print($"[Perf] {now} fps, scripts {Read(Performance.Monitor.TimeProcess) * 1000:F1} ms, physics {Read(Performance.Monitor.TimePhysicsProcess) * 1000:F1} ms, " +
            $"drawing {RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu():F1} ms on the processor and {RenderingServer.ViewportGetMeasuredRenderTimeGpu(view):F1} ms on the card, " +
            $"{Read(Performance.Monitor.RenderTotalDrawCallsInFrame):F0} draw calls ({RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} for shadows), {Read(Performance.Monitor.RenderTotalObjectsInFrame):F0} objects, {Read(Performance.Monitor.RenderTotalPrimitivesInFrame):F0} triangles, " +
            $"{Read(Performance.Monitor.RenderVideoMemUsed) / 1048576:F0} MB of video memory");
    }
}
