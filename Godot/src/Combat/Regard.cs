using Godot;

namespace SpiderBrowser.Combat;

internal sealed class Regard
{
    public const int Plain = 4, Vague = 5, Lost = 6, Unseen = 7;

    public object? Whom { get; private set; }
    public int Level { get; private set; } = Lost;
    public Vector3? Place { get; private set; }
    private float _far = float.MaxValue;

    public void Anew() => (Level, _far) = (Lost, float.MaxValue);

    public bool Better(int level, float far) => level < Level || level == Level && far < _far;

    public void Take(object whom, int level, float far, Vector3 place)
    {
        if (Better(level, far)) (Whom, Level, _far, Place) = (whom, level, far, place);
    }
}
