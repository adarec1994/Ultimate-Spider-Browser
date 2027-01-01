using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const int OpenCity = 24, GoalSteps = 13, StrongestHealth = 3;
    private const float MostHealth = 200f, FirstMoments = 3f, Settled = 2f;
    private static readonly int[] Unmade = [2, 6, 7, 13, 14, 25, 26, 33, 34];

    public bool Roams { get; internal set; }
    private double _opened;
    private float _unkept = -1f;
    private bool Opening => Roams && Played - _opened < FirstMoments;

    private void OpenTheCity()
    {
        void Raise(string name, float value, int index = 0) => SetVar(name, MathF.Max(value, Var(name, index)), index);
        void RaiseAll(string name, Func<int, bool>? wanted = null)
        {
            for (int i = 0; i < Room(name); ++i)
                if (wanted == null || wanted(i)) Raise(name, 1f, i);
        }
        Raise("gv_num_current_story", OpenCity);
        Raise("gv_combat_level", 4f);
        Raise("gv_obj_list_needed", GoalSteps - 1);
        foreach (string name in new[] { "gv_story_finished", "gv_venom_story_finished", "gv_current_venom_city_tod", "gv_torch_race_000_done", "gv_torch_race_unlocked_2" }) Raise(name, 1f);
        foreach (string name in new[] { "gv_tour_prog", "gv_race_prog", "gv_token_prog", "gv_shen_prog", "gv_master_prog" }) RaiseAll(name, i => i < GoalSteps);
        RaiseAll("gv_unlockable_chars", i => Array.IndexOf(Unmade, i) < 0);
        RaiseAll("gv_unlockable_concept");
        RaiseAll("gv_city_tutorials");
        _facts["SWING_SPEED"] = MathF.Max(1f, Fact("SWING_SPEED"));
        Strengthen();
        if (_city.RoamSlot == SavedGame.Roam && !_city.TemporarySession) _city.Tokens?.Hand(this);
    }

    private void Strengthen()
    {
        SetVar("gv_health_ulocked", StrongestHealth);
        SetVar("gv_current_max_hitpoints", MostHealth);
    }

    private int Room(string name)
    {
        if (!_machine.Saved.Offsets.TryGetValue(name, out int at)) return 0;
        return _machine.Saved.Offsets.Values.Where(o => o > at).DefaultIfEmpty(_machine.Saved.Cells.Length).Min() - at;
    }

    private void Changed()
    {
        if (Roams) _unkept = Settled;
    }

    private void KeepUp(float dt)
    {
        Calms();
        Dispatches(dt);
        if (!Roams) return;
        if (Var("gv_health_ulocked") < StrongestHealth && _hero.Player is { } hero and not Venom)
        {
            Strengthen();
            if (!hero.KeepsHealth) hero.SetMostHitPoints(MostHealth);
            _city.ShowHealth(StrongestHealth);
        }
        if (_unkept < 0f || !MaySave || _missions.Active) return;
        _unkept -= dt;
        if (_unkept < 0f) KeepRoam();
    }

    internal bool KeepRoam()
    {
        if (!Roams || _city.TemporarySession || !MaySave) return false;
        _unkept = -1f;
        return Keep().Store(_city.RoamSlot);
    }
}
