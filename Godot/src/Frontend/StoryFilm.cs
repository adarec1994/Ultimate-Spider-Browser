using Godot;
using SpiderBrowser.Models;
using System;
using System.IO;

namespace SpiderBrowser.Frontend;

internal sealed partial class StoryFilm : CanvasLayer
{
    private static string? _decoder;
    private readonly IntroMovie _movie;
    private readonly AudioStreamPlayer _sound = new();
    private readonly TextureRect _picture = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore
    };
    public bool Over { get; private set; }

    private StoryFilm(IntroMovie movie) => _movie = movie;

    internal static StoryFilm? Show(Node place, GameAssets assets, string name, float gain)
    {
        if (DisplayServer.GetName() == "headless") return null;
        bool there = assets.TryGet($"game://movies/pc/{name}.dat", out var entry);
        if (!there || (_decoder ??= IntroMovie.FindDecoder()) is not { } decoder)
        {
            GD.PushWarning($"[Story] {name} is skipped: " + (there ? "FFmpeg is unavailable." : "there is no such film."));
            return null;
        }
        try
        {
            var sound = SpiderBrowser.Story.SoundBanks.Of(assets).Read(GameAssets.Hash(name));
            var film = new StoryFilm(new IntroMovie(decoder, entry, sound == null, 0f)) { Name = "Film", Layer = 50, ProcessMode = ProcessModeEnum.Always };
            (film._sound.Stream, film._sound.VolumeLinear) = (sound, gain);
            place.AddChild(film);
            film.GetTree().Paused = true;
            return film;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            GD.PushWarning($"[Story] {name}: {e.Message}");
            return null;
        }
    }

    public override void _Ready()
    {
        var dark = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (Control sheet in new Control[] { dark, _picture })
        {
            AddChild(sheet);
            sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        AddChild(_sound);
    }

    public override void _Process(double delta)
    {
        if (Over) return;
        bool on = _movie.Update(delta, _sound);
        _picture.Texture = _movie.Picture;
        if (!on) End();
    }

    public override void _Input(InputEvent input)
    {
        if (ChatBox.Writes) return;
        if (Over) return;
        GetViewport().SetInputAsHandled();
        if (Ends(input)) End();
    }

    internal static bool Ends(InputEvent input)
    {
        return input is InputEventKey { Pressed: true, Echo: false } key && (Which(key.Keycode) || Which(key.PhysicalKeycode)) ||
            input is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.Start };
        static bool Which(Key key) => key is Key.Escape or Key.Enter or Key.KpEnter or Key.Space;
    }

    internal void End()
    {
        if (Over) return;
        Over = true;
        if (IsInsideTree()) GetTree().Paused = false;
        QueueFree();
    }

    public override void _ExitTree()
    {
        if (!Over) GetTree().Paused = false;
        Over = true;
        _picture.Texture = null;
        _movie.Dispose();
    }
}
