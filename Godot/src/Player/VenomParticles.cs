using Godot;
using SpiderBrowser.Archive;
using SpiderBrowser.Models;
using System;
using System.Text;

namespace SpiderBrowser.Player;

internal static class VenomParticles
{
    internal static void Attach(Node parent, GameAssets assets, GameEntry model, byte[] data, bool wall)
    {
        var group = new Node3D { Name = wall ? "WallBurst" : "LandingBurst" };
        parent.AddChild(group);
        int I(int at) => BitConverter.ToInt32(data, at);
        float F(int at) => BitConverter.ToSingle(data, at);
        int count = wall ? 2 : 4;
        for (int at = 0; at <= data.Length - 144 - count * 4; at += 8)
        {
            int size = I(at);
            if (size < count * 0x540 || size > data.Length - at || I(at + 4) != count ||
                I(at + 12) != count || I(at + 16) != 1 || I(at + 20) != size - 20) continue;
            int table = at + 144;
            int end = at + size;
            int text = end;
            int Offset(int ptr) => table + (I(ptr) - I(at + 8));
            for (int i = 0; i < count; i++)
            {
                if (text >= data.Length) break;
                int next = Array.IndexOf(data, (byte)0, text);
                if (next <= text || next - text > 128) break;
                string name = Encoding.ASCII.GetString(data, text, next - text).ToUpperInvariant();
                text = next + 1;
                int layer = Offset(table + i * 4);
                if (layer < table || layer > end - 28 || I(layer) is < 1 or > 256) continue;
                int style = Offset(layer + 20), actions = Offset(layer + 24);
                if (style < table || style > end - 0x540 || I(style) != 7 ||
                    actions != style + 0x540 || actions > end - 24) continue;
                int spawn = Offset(actions + 20);
                if (spawn < actions || spawn > end - 68 || I(spawn) != 23) continue;
                int args = Offset(spawn + 28);
                if (args < spawn || args > end - 64) continue;
                int life = Offset(args + 8 * 4);
                if (life < args || life > end - 12 || I(life) is not (8 or 10)) continue;
                float low = F(life + 4), high = I(life) == 8 ? F(life + 8) : low;
                if (!(low > 0 && low <= high && high <= 10)) continue;
                if (assets.ResolveTexture(model, name) is not { } texture) continue;

                Color Tint(int p) => new(F(p), F(p + 4), F(p + 8), F(p + 12));
                var fade = new Gradient();
                var palette = new Gradient();
                var growth = new Curve { MaxValue = 12 };
                var times = new float[16];
                var values = new Color[16];
                var colors = new Color[8];
                var offsets = new float[8];
                for (int j = 0; j < 8; j++)
                {
                    colors[j] = Tint(style + 96 + j * 16);
                    offsets[j] = j / 7f;
                }
                palette.Offsets = offsets;
                palette.Colors = colors;
                for (int j = 0; j < 16; j++)
                {
                    times[j] = j / 15f;
                    values[j] = Tint(style + 224 + j * 16);
                    growth.AddPoint(new Vector2(times[j], F(style + 656 + j * 16)),
                        0, 0, Curve.TangentMode.Linear, Curve.TangentMode.Linear);
                }
                fade.Offsets = times;
                fade.Colors = values;
                int frames = Math.Clamp(I(style + 28), 1, 4);
                bool halo = name == "FX_HALO_02";
                var mat = new StandardMaterial3D
                {
                    AlbedoTexture = texture, TextureRepeat = false, VertexColorUseAsAlbedo = true,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BillboardMode = halo ? BaseMaterial3D.BillboardModeEnum.Disabled : BaseMaterial3D.BillboardModeEnum.Particles,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled, ParticlesAnimHFrames = frames
                };
                float width = F(style + 640), height = F(style + 644);
                var quad = new QuadMesh
                {
                    Size = new Vector2(width, height), Material = mat,
                    CenterOffset = name == "FX_GROUNDSMOKE" ? Vector3.Up * (height * 0.43f) : Vector3.Zero,
                    Orientation = halo ? PlaneMesh.OrientationEnum.Y : PlaneMesh.OrientationEnum.Z
                };
                float start = F(spawn + 52), stop = F(spawn + 56);
                var velocity = new Vector3(F(style + 1232), F(style + 1236), F(style + 1240));
                var spread = new Vector3(F(style + 1248), F(style + 1252), F(style + 1256));
                var gravity = new Vector3(F(style + 1264), F(style + 1268), F(style + 1272));
                float drag = 0f;
                int operations = I(actions + 4);
                for (int j = 1; j < operations && j < 16 && actions + 24 + 4 * j <= end; j++)
                {
                    int op = Offset(actions + 20 + 4 * j);
                    if (op < actions || op > end - 60) continue;
                    if (I(op) == 37 && op <= end - 68)
                        gravity = new Vector3(F(op + 56), F(op + 60), F(op + 64));
                    if (I(op) == 39) drag = F(op + 56);
                }
                var cloud = new CpuParticles3D
                {
                    Name = name, Emitting = false, OneShot = true, LocalCoords = false,
                    Amount = I(layer), Lifetime = high, LifetimeRandomness = 1f - low / high,
                    Explosiveness = Mathf.Clamp(1f - (stop - start) / high, 0f, 1f),
                    Mesh = quad, ColorRamp = fade, ColorInitialRamp = palette, ScaleAmountCurve = growth,
                    ScaleAmountMin = Mathf.Clamp(F(style + 528) / Math.Max(width, 0.001f), 0.01f, 1f),
                    AngleMin = F(style + 960), AngleMax = F(style + 1072),
                    AngularVelocityMin = F(style + 964), AngularVelocityMax = F(style + 1076),
                    AnimOffsetMax = frames > 1 ? 0.999f : 0f, Gravity = gravity,
                    Direction = wall ? Vector3.Forward : Vector3.Up,
                    Spread = wall ? 64f : 90f, DampingMin = drag, DampingMax = drag,
                    InitialVelocityMin = velocity.Length() * 0.5f,
                    InitialVelocityMax = velocity.Length() + spread.Length(),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                int origin = Offset(args), speed = Offset(args + 40);
                Vector3 Vec(int p) => new(F(p), F(p + 4), F(p + 8));
                if (origin >= args && origin <= end - 16 && I(origin) == 11)
                    cloud.Position = Vec(origin + 4);
                if (speed >= args && speed <= end - 20 && I(speed) == 21)
                {
                    velocity = Vec(speed + 4);
                    cloud.InitialVelocityMin = velocity.Length();
                    cloud.InitialVelocityMax = velocity.Length() + F(speed + 16);
                }
                if (origin >= args && origin <= end - 44 && I(origin) == 16 &&
                    speed >= args && speed <= end - 44 && I(speed) == 16)
                {
                    var points = new Vector3[64];
                    var normals = new Vector3[points.Length];
                    for (int j = 0; j < points.Length; j++)
                    {
                        var angle = Mathf.Tau * j / points.Length;
                        Vector3 Radial(int p) => Vec(p + 16) * Mathf.Cos(angle) + Vec(p + 28) * Mathf.Sin(angle);
                        points[j] = Vec(origin + 4) + Radial(origin) * F(origin + 40);
                        normals[j] = Radial(speed).Normalized();
                    }
                    cloud.EmissionShape = CpuParticles3D.EmissionShapeEnum.DirectedPoints;
                    cloud.EmissionPoints = points;
                    cloud.EmissionNormals = normals;
                    cloud.Spread = 0;
                    cloud.Direction = Vector3.Back;
                    cloud.InitialVelocityMin = cloud.InitialVelocityMax = F(speed + 40);
                }
                cloud.SetMeta("delay", start);
                cloud.SetMeta("velocity", velocity);
                group.AddChild(cloud);
            }
            break;
        }
    }
}
