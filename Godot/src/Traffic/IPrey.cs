using Godot;

namespace SpiderBrowser.Traffic;

internal interface IPrey
{
    bool Active { get; }
    IPrey Real => this;
    Vector3 Position { get; }
    bool Edible { get; }
    bool Graspable => Edible;
    bool Fed { get; }
    Transform3D? Held { get; }
    bool Swallowed { get; set; }
    void Seize(string clip, Transform3D at);
    void Carry(Transform3D at);
    bool Bite(float damage);
    bool Stays => false;
    void Fling(Transform3D from);
    float Spurns => 0f;
    void Burst(Transform3D from) { }
    float Points => 0f;
    void Discard();
    void Vanish();
}
