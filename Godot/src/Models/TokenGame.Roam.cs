namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private static readonly string[] Grades = ["easy", "medium", "hard", "insane"], Storms = ["000", "00", "01", "02", "03"];

    internal void Hand(Story.Story story)
    {
        void Add(string name, int index = 0) => story.SetVar(name, story.Var(name, index) + 1f, index);
        foreach (var site in _sites)
        {
            if (!site.Pickup || !_found.Contains(site.Id) || story.Var("gv_token_collected", site.Id) > 0f) continue;
            story.SetVar("gv_token_collected", 1f, site.Id);
            Add("gv_token_tally", site.Type);
        }
        foreach (var (id, time) in _best)
        {
            if (story.Var("gv_trick_marker_complete_status", id) > 0f) continue;
            var race = _tricks[id];
            story.SetVar("gv_trick_marker_best_time", time, id);
            foreach (string what in new[] { "attempted", "complete" }) story.SetVar($"gv_trick_marker_{what}_status", 1f, id);
            for (int i = 0; i < race.Medal(time); ++i) story.SetVar($"gv_trick_marker_{Metals[i]}_medal_status", 1f, id);
            Add($"gv_{Grades[race.Tier]}_trick_races_completed");
        }
        while (story.Var("gv_total_storm_races_completed") is var won && won < _wins)
        {
            story.SetVar($"gv_torch_race_{Storms[(int)won]}_done", 1f);
            Add("gv_total_storm_races_completed");
        }
    }
}
