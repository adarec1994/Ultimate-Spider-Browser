using Godot;

namespace SpiderBrowser.Models;

internal sealed record PersonMaterial(Texture2D? Ink, Vector4 Tint, bool Lit, bool Dims = true, bool Shines = false);
