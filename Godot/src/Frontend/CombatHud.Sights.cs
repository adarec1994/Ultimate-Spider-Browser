using Godot;
using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Frontend;

public partial class CombatHud
{
    private float _sights, _locks;
    private Vector3 _lockAt;

    private bool Peers(float dt)
    {
        var sights = (_city.ActiveHero as AgentVenom)?.Sights ?? default;
        _sights = Mathf.MoveToward(_sights, sights.Shown ? 1f : 0f, dt / 0.14f);
        _locks = Mathf.MoveToward(_locks, sights is { Shown: true, Locked: not null } ? 1f : 0f, dt / 0.16f);
        if (sights.Locked is { } at) _lockAt = at;
        return _sights > 0f || _locks > 0f;
    }

    private void Claw(Vector2 centre, float angle, float inner, float outer, float bend, Color color, float wide)
    {
        const int Steps = 7;
        var points = new Vector2[Steps + 1];
        for (int i = 0; i <= Steps; ++i)
        {
            float along = (float)i / Steps;
            points[i] = centre + Vector2.FromAngle(angle + bend * along * along) * Mathf.Lerp(outer, inner, along);
        }
        for (int layer = 0; layer < 2; ++layer)
            for (int i = 0; i < Steps; ++i)
            {
                float thick = wide * (1.15f - 0.95f * i / Steps) + (layer == 0 ? 3f : 0f);
                DrawLine(points[i], points[i + 1], layer == 0 ? Colors.Black with { A = color.A } : color, thick, true);
            }
    }

    private void DrawSights(Transform2D page)
    {
        if (_sights <= 0f || (_city.ActiveHero as AgentVenom)?.Sights is not { } sights) return;
        DrawSetTransformMatrix(Transform2D.Identity);
        float zoom = page.X.X;
        var middle = Size * 0.5f;
        var tint = sights.Dry > 0f ? new Color("ff4a3c") : sights.On ? new Color("ff6a5a") : Glow;
        if (sights.Scope > 0f)
        {
            DrawScope(page, sights.Scope, sights.Zoom, tint, sights.Kick);
            return;
        }
        if (sights.Charge > 0f)
        {
            var ice = new Color("5fdcff").Lerp(Colors.White, sights.Charge >= 1f ? 0.5f + 0.5f * MathF.Sin(_clock * 24f) : 0f);
            var ring = _locks > 0.5f && GetViewport().GetCamera3D() is { } view && !view.IsPositionBehind(_lockAt) ? view.UnprojectPosition(_lockAt) : middle;
            DrawArc(ring, 27f * zoom, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * sights.Charge, 48, Colors.Black, 7f * zoom, true);
            DrawArc(ring, 27f * zoom, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * sights.Charge, 48, ice, 4f * zoom, true);
        }
        if (_locks < 1f)
        {
            float open = (9f + 7f * sights.Kick + 10f * (1f - _sights)) * zoom;
            for (int i = 0; i < 4; ++i) Claw(middle, Mathf.Pi / 4f + i * Mathf.Pi / 2f, open, open + 8f * zoom, 0.3f, tint with { A = _sights * (1f - _locks) }, 3f * zoom);
            DrawCircle(middle, 2.6f * zoom, Colors.Black with { A = _sights * (1f - _locks) });
            DrawCircle(middle, 1.5f * zoom, tint with { A = _sights * (1f - _locks) });
        }
        if (_locks <= 0f || GetViewport().GetCamera3D() is not { } camera || camera.IsPositionBehind(_lockAt)) return;
        var spot = camera.UnprojectPosition(_lockAt);
        float far = Math.Clamp(9f / MathF.Max(1f, camera.GlobalPosition.DistanceTo(_lockAt)), 0.45f, 1.5f), wide = (24f * far + 26f * (1f - _locks) + 4f * sights.Kick) * zoom;
        for (int i = 0; i < 4; ++i) Claw(spot, _clock * 1.1f + i * Mathf.Pi / 2f, wide, wide + 13f * far * zoom, 0.75f, (sights.Dry > 0f ? tint : new Color("ff5a4a")) with { A = _locks }, 4.2f * far * zoom);
        DrawCircle(spot, 3f * zoom, Colors.Black with { A = _locks });
        DrawCircle(spot, 1.8f * zoom, new Color("ff5a4a") with { A = _locks });
    }

    private void DrawScope(Transform2D page, float share, float zoom, Color tint, float kick)
    {
        float unit = page.X.X, round = Size.Y * (0.43f + 0.012f * kick) * Mathf.Lerp(1.5f, 1f, share), wide = Size.Length();
        var middle = Size * 0.5f;
        var black = Colors.Black with { A = share };
        DrawArc(middle, round + 0.5f * wide, 0f, Mathf.Tau, 96, black, wide);
        DrawArc(middle, round, 0f, Mathf.Tau, 96, Flesh with { A = share }, 4f * unit, true);
        DrawArc(middle, round - 5f * unit, 0f, Mathf.Tau, 96, Colors.Black with { A = 0.45f * share }, 7f * unit, true);
        for (int i = 0; i < 4; ++i)
        {
            var way = Vector2.FromAngle(i * Mathf.Pi / 2f);
            DrawLine(middle + way * round, middle + way * round * 0.42f, black, 5f * unit, true);
            DrawLine(middle + way * round * 0.42f, middle + way * 7f * unit, black, 1.4f * unit, true);
            for (int n = 1; n <= 4; ++n) DrawCircle(middle + way * round * 0.1f * n, 1.7f * unit, black);
        }
        DrawCircle(middle, 3.1f * unit, black);
        DrawCircle(middle, 2f * unit, (tint == Glow ? LinkColor : tint) with { A = share });
        DrawSetTransformMatrix(page);
        _body?.Write(this, $"X{zoom:0}", new Vector2(320f, 402f), 0.9f, LinkColor with { A = share }, true);
        _body?.Write(this, Player.Binds.Told(Player.Pads.InUse ? Player.Pads.Draw(Player.Sign.R3) : "\"R\"") + " ZOOM", new Vector2(320f, 454f), 0.75f, TextColor with { A = share }, true);
        DrawSetTransformMatrix(Transform2D.Identity);
    }
}
