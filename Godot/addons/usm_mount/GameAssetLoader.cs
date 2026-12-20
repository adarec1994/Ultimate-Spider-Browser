#if TOOLS
using Godot;
using SpiderBrowser.Models;
using System;
using System.IO;

namespace SpiderBrowser.Editor;

[Tool, GlobalClass]
public partial class GameAssetLoader : ResourceFormatLoader
{
    internal static Action? EnsureInitialMount;

    public override string[] _GetRecognizedExtensions() => ["pcm", "dds"];

    public override string _GetResourceType(string path)
    {
        if (!path.StartsWith("game://", StringComparison.OrdinalIgnoreCase)) return "";
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pcm" => "PackedScene",
            ".dds" => "Texture2D",
            _ => ""
        };
    }

    public override bool _RecognizePath(string path, StringName type) => _GetResourceType(path).Length != 0;
    public override bool _Exists(string path) => _GetResourceType(path).Length != 0 &&
        GameModel.Assets != null && GameModel.Assets.TryGet(path, out _);
    public override bool _HandlesType(StringName type) =>
        type.ToString() is "PackedScene" or "Texture2D" or "ImageTexture" or "Resource";

    public override Variant _Load(string path, string originalPath, bool useSubThreads, int cacheMode)
    {
        if (GameModel.Assets == null && OS.GetThreadCallerId() == OS.GetMainThreadId())
            EnsureInitialMount?.Invoke();
        if (_GetResourceType(path) == "PackedScene")
        {
            string name = Path.GetFileNameWithoutExtension(path).ValidateNodeName();
            var model = new GameModel { Name = name, GamePath = path };
            model.PrepareSourceRig();
            var scene = new PackedScene { ResourceName = name };
            Error result = scene.Pack(model);
            model.Free();
            if (result != Error.Ok) return (int)result;
            return scene;
        }
        if (GameModel.Assets is { } assets && assets.TryGet(path, out var entry) &&
            assets.Texture(entry) is { } texture) return texture;
        return (int)Error.FileNotFound;
    }
}
#endif
