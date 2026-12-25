using System;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal sealed class Tuning
{
    private readonly Dictionary<string, float> _values = new(StringComparer.OrdinalIgnoreCase), _set = new(StringComparer.OrdinalIgnoreCase);

    internal float this[string name] { set => _values[name] = value; }
    internal void Set(string name, float value) => _set[name] = value;
    internal void Restore() => _set.Clear();
    internal float Get(string name, float fallback = 0f) => _set.Count > 0 && _set.TryGetValue(name, out float set) ? set : _values.GetValueOrDefault(name, fallback);
    internal bool Flag(string name, bool fallback = false) =>
        _set.TryGetValue(name, out float value) || _values.TryGetValue(name, out value) ? value != 0f : fallback;
}
