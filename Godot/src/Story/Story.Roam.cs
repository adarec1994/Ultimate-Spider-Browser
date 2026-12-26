using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const int OpenCity = 24, StrongestHealth = 3;
    private const float MostHealth = 200f, FirstMoments = 3f;

    public bool Roams { get; internal set; }
    private double _opened;
    private bool Opening => Roams && Played - _opened < FirstMoments;

    private void OpenTheCity()
    {
        SetVar("gv_num_current_story", OpenCity);
        foreach (string name in new[] { "gv_story_finished", "gv_venom_story_finished", "gv_current_venom_city_tod", "gv_torch_race_000_done" }) SetVar(name, 1f);
        SetVar("gv_health_ulocked", StrongestHealth);
        SetVar("gv_current_max_hitpoints", MostHealth);
        for (int i = 0; i < Room("gv_city_tutorials"); ++i) SetVar("gv_city_tutorials", 1f, i);
        foreach (var (id, type) in _city.Tokens?.Kept ?? [])
        {
            SetVar("gv_token_collected", 1f, id);
            SetVar("gv_token_tally", Var("gv_token_tally", type) + 1f, type);
        }
    }

    private int Room(string name)
    {
        if (!_machine.Saved.Offsets.TryGetValue(name, out int at)) return 0;
        return _machine.Saved.Offsets.Values.Where(o => o > at).DefaultIfEmpty(_machine.Saved.Cells.Length).Min() - at;
    }

    internal bool KeepRoam() => Roams && _arena != null && Keep().Store(SavedGame.Roam);
}
