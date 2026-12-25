namespace SpiderBrowser.Traffic;

internal enum Light { Red, Amber, Green }

internal sealed class TrafficSignals
{
    private const float GreenTime = 30f, AmberTime = 4f;
    private bool _green;
    private int _axis;
    private float _time;

    public (bool Green, int Axis, float Time) State
    {
        get => (_green, _axis, _time);
        set => (_green, _axis, _time) = value;
    }

    public void Advance(float dt)
    {
        _time -= dt;
        if (_time > 0f) return;
        _green = !_green;
        if (_green) _axis ^= 1;
        _time = _green ? GreenTime : AmberTime;
    }

    public Light For(int slot) => (slot & 1) != _axis ? Light.Red : _green ? Light.Green : Light.Amber;
}
