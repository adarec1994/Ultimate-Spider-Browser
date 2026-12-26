using Godot;
using SpiderBrowser.Combat;
using System.Collections.Generic;

namespace SpiderBrowser.Player;

internal interface IHeroWeb
{
    Vector3 Grip { get; }
    void Fire(SpiderMan body);
    void Shoot(string limb, IMark? mark, Vector3 end) { }
    void LetGo(string limb) { }
    void Release();
    void Reset();
    void Signals(SpiderMan body, List<ClipSignal> signals);
    void UpdateStrand(SpiderMan body, Vector3 hand, float dt);
}
