using Godot;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal interface IHeroWeb
{
    Vector3 Grip { get; }
    void Fire(SpiderMan body);
    void Shoot(SpiderMan body, Vector3 target) { }
    void Release();
    void Reset();
    void Signals(SpiderMan body, List<ClipSignal> signals);
    void UpdateStrand(SpiderMan body, Vector3 hand, float dt);
}
