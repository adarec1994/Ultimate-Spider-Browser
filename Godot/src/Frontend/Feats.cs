using SpiderBrowser.Models;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

internal sealed class Feats
{
    private const int Landmarks = 15, Comics = 75, Secrets = 100, Races = 55, VenomRaces = 19, Tours = 16, TorchRaces = 5, Characters = 40, Covers = 79;
    private readonly List<string> _all = [];

    private void Count(float have, int most, string what)
    {
        if (have > 0f) _all.Add(have >= most ? $"All {most} {what}" : $"{(int)have} of {most} {what}");
    }

    private void Many(float have, string one, string many)
    {
        if (have > 0f) _all.Add((int)have == 1 ? one : string.Format(many, (int)have));
    }

    private static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}.{(int)(seconds * 100f) % 100:00}";

    private static string Hours(double seconds) => seconds >= 3600 ? $"{(int)(seconds / 3600)} h {(int)(seconds / 60) % 60} min played" : $"{(int)(seconds / 60)} min played";

    private void Tell(Func<string, int, float> var, Func<string, float> fact, double played, int story, bool finished)
    {
        float Sum(string name, int count) => Enumerable.Range(0, count).Count(i => var(name, i) > 0f);
        float Added(string venom) => new[] { "easy", "medium", "hard", "insane" }.Sum(g => var($"gv_{g}_{venom}trick_races_completed", 0));
        Count(var("gv_token_tally", 0), Landmarks, "landmarks found");
        Count(var("gv_token_tally", 1), Comics, "comic covers collected");
        Count(var("gv_token_tally", 2), Secrets, "secret tokens found");
        Count(Added(""), Races, "trick races won");
        Count(Added("venom_"), VenomRaces, "Venom races won");
        Many(Sum("gv_trick_marker_gold_medal_status", Races), "1 gold medal", "{0} gold medals");
        Many(Sum("gv_trick_marker_ultimate_medal_status", Races), "1 ultimate medal", "{0} ultimate medals");
        var timed = Enumerable.Range(0, Races).Where(i => var("gv_trick_marker_best_time", i) > 0f).ToArray();
        if (timed.Length > 0 && timed[Random.Shared.Next(timed.Length)] is var race) _all.Add($"Best time in race {race + 1}: {Clock(var("gv_trick_marker_best_time", race))}");
        Many(Math.Max(var("gv_hot_pursuit_best_score", 0), Math.Max(Math.Max(fact("HOT_PURSUIT_RHINO"), fact("HOT_PURSUIT_BEETLE")), Math.Max(fact("HOT_PURSUIT_CARNAGE"), fact("HOT_PURSUIT_AGENTVENOM")))), "Hot Pursuit high score: 1", "Hot Pursuit high score: {0:N0}");
        Many(var("gv_total_storm_races_completed", 0), "Beat the Human Torch once", "Beat the Human Torch {0} times");
        if (var("gv_total_storm_races_completed", 0) >= TorchRaces) _all[^1] = "Undefeated by the Human Torch";
        Count(fact("COMBAT_TOURS_COMPLETED_TOT_COUNT"), Tours, "combat tours cleared");
        Many(fact("CITY_EVENTS_COMPLETED_TOT_COUNT"), "1 city event completed", "{0} city events completed");
        Many(new[] { "ftb", "merc", "skin", "srk" }.Sum(g => var($"gv_{g}_members_defeated", 0)), "1 gang member beaten", "{0:N0} gang members beaten");
        Count(Sum("gv_unlockable_chars", Characters), Characters, "characters unlocked");
        Count(Sum("gv_unlockable_covers", Covers), Covers, "classic covers unlocked");
        if (finished) _all.Add("Story finished");
        else if (Chapters.Reached(story) is > 1 and var reached) _all.Add($"Reached chapter {reached} of {Chapters.Count}");
        if (played >= 60) _all.Add(Hours(played));
    }

    private static string Pick(List<string> all, string before)
    {
        if (all.Count == 0) return "";
        if (all.Count > 1) all.Remove(before);
        return all[Random.Shared.Next(all.Count)];
    }

    internal static string Of(CityWorld? city, SavedGame? saved, string before)
    {
        var feats = new Feats();
        if (city?.Story is { Echoes: false } story) feats.Tell(story.Var, story.Fact, story.Played, (int)story.Var("gv_num_current_story"), story.Finished);
        else if (city?.Tokens is { } tokens)
        {
            feats.Count(tokens.Collected, tokens.TotalOf(0) + tokens.TotalOf(1) + tokens.TotalOf(2), "tokens found");
            feats.Count(tokens.Medals, tokens.RaceCount, "trick races medalled");
            feats.Count(tokens.StormWins, tokens.Challenges, "Human Torch races won");
        }
        else if (saved != null)
            feats.Tell((name, i) => saved.Cells.TryGetValue(name, out var cells) && i < cells.Length ? BitConverter.Int32BitsToSingle(cells[i]) : 0f, name => saved.Facts.GetValueOrDefault(name), saved.Played, saved.Chapter, saved.Finished);
        if (city?.Role == HeroRole.Agent)
        {
            feats.Many(Evolution.Mine.Earned, "1 EVO earned", "{0:N0} EVO earned");
            feats.Many(Evolution.Traits.Sum(t => Evolution.Mine.Level(t.Gene)), "1 upgrade grown", "{0} upgrades grown");
        }
        return Pick(feats._all, before);
    }
}
