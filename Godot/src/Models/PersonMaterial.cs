using Godot;

namespace SpiderBrowser.Models;

// Person shading inputs. The blend mode is read separately in PcmPass.
internal sealed record PersonMaterial(Texture2D? Ink, Vector4 Tint, bool Lit);
