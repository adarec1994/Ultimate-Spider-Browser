using Godot;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Models;

internal sealed partial class FilmReel : Node
{
    private const string Key = "_usm_films";

    private readonly MeshInstance3D? _model;
    private readonly List<(int Surface, StringName Slot, Texture2D[] Pictures)> _films = [];
    private int _shown = -1;

    public FilmReel() { }

    private FilmReel(MeshInstance3D model, bool runs)
    {
        (_model, Name, ProcessMode) = (model, "Films", runs ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled);
        for (int i = 0; i < model.Mesh.GetSurfaceCount(); ++i)
        {
            if (model.Mesh.SurfaceGetMaterial(i) is not { } material || !material.HasMeta(Key)) continue;
            foreach (var (slot, pictures) in material.GetMeta(Key).AsGodotDictionary())
                _films.Add((i, new StringName(slot.AsString()), pictures.AsGodotObjectArray<Texture2D>()));
        }
    }

    public static int Clock => (int)Math.Round(Time.GetTicksMsec() * 0.03);

    internal static void Note(Material material, string slot, Texture2D?[]? pictures)
    {
        if (pictures is not { Length: > 1 }) return;
        using var places = material.HasMeta(Key) ? material.GetMeta(Key).AsGodotDictionary() : [];
        var film = new Godot.Collections.Array();
        foreach (var picture in pictures) if (picture != null) film.Add(picture);
        places[slot] = film;
        material.SetMeta(Key, places);
    }

    internal static void Attach(MeshInstance3D model, bool runs)
    {
        var reel = new FilmReel(model, runs);
        if (reel._films.Count > 0) model.AddChild(reel);
        else reel.Free();
    }

    public static void Set(Node body, int? picture)
    {
        foreach (var child in body.GetChildren()) Set(child, picture);
        if (body is not FilmReel reel) return;
        reel.ProcessMode = picture == null ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        if (picture is { } held) reel.Show(held);
    }

    public override void _Process(double delta) => Show(Clock);

    private void Show(int picture)
    {
        if (_model == null || picture == _shown) return;
        _shown = picture;
        foreach (var (surface, slot, pictures) in _films)
        {
            if (_model.GetSurfaceOverrideMaterial(surface) is not ShaderMaterial material)
            {
                if (_model.Mesh.SurfaceGetMaterial(surface) is not ShaderMaterial source) continue;
                _model.SetSurfaceOverrideMaterial(surface, material = (ShaderMaterial)source.Duplicate());
            }
            material.SetShaderParameter(slot, pictures[picture % pictures.Length]);
        }
    }
}
