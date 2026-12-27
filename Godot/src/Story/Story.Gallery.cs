using Godot;
using SpiderBrowser.Models;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const uint EntityFile = 4;
    private StoryEntity? _exhibit;

    internal void Exhibit(Node3D body, string pack, string name)
    {
        PutAway();
        if (Echoes || Pack(pack) is not { } home || _assets.Find(Inside(home), EntityFile, GameAssets.Hash(name)) is not { } entity ||
            ScriptOf(entity) is not { } script || Role(null, home, script) is not { } role) return;
        _exhibit = new StoryEntity { Name = name, File = name, Owner = role, Body = body, Home = home };
        _entities.Add(_exhibit);
        _exhibit.Own = _machine.Make(role, "ENX_MASTER_OBJECT", _machine.IdOf(_exhibit));
    }

    internal void Enliven(float step)
    {
        if (_exhibit?.Own is not { } own) return;
        _machine.Advance(step, own.Module);
        Sweep();
    }

    internal void PutAway()
    {
        if (_exhibit is not { } figure) return;
        _exhibit = null;
        if (figure.Own is { } own) Unload(own.Module, true);
    }
}
