using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SpiderBrowser.Story;

public sealed class StoryShortcut
{
    public required string Name { get; set; }
    public string Handler = "";
    public int Id;
    internal ScriptModule Owner = null!;
}

public partial class Story
{
    private const int FirstText = 478, UntieThem = 266;

    private readonly List<StoryShortcut> _shortcuts = [];
    private StoryHud? _screen;
    private const int Failed = 3, Completed = 4;
    private int _boxLook, _textLook;

    public StoryHud? Screen => _screen;
    public IReadOnlyList<StoryShortcut> Shortcuts => _shortcuts;
    public int Answer { get; set; } = -1;
    public string MissionText { get; private set; } = "";
    public string LastQuestion { get; private set; } = "";

    internal string Words(int id) => Hud?.Words(id + FirstText) ?? "";

    private string Compose(int id, ScriptCall call, int count)
    {
        string text = Words(id);
        var made = new StringBuilder();
        for (int i = 0; i < text.Length; ++i)
        {
            if (text[i] != '%' || i + 1 >= text.Length)
            {
                made.Append(text[i]);
                continue;
            }
            char kind = text[++i];
            if (kind == '%') made.Append('%');
            if (kind is not ('d' or 'f' or 's' or 'z') || count-- <= 0) continue;
            made.Append(kind switch
            {
                'd' => call.Whole().ToString(CultureInfo.InvariantCulture),
                'f' => call.Number().ToString("0.##", CultureInfo.InvariantCulture),
                's' => Words(call.Whole()),
                _ => call.Text()
            });
        }
        return made.ToString();
    }

    private void Worry(StoryAlarm alarm, float left)
    {
        if (left is not (>= 0f and <= 1f)) return;
        static int Step(float left) => Math.Min(24, (int)((1f - left) * 25f));
        if (alarm.Of is { Valid: true } someone) alarm.Place = someone.Place;
        var at = GameSpace.ToGodot(alarm.Place);
        if (Step(left) != Step(alarm.Left)) Hud?.Play("FE_TAM_COUNTDOWN", at, 2f - left);
        if (alarm.Left > 0.3f && left <= 0.3f && !GodotObject.IsInstanceValid(alarm.Bell)) alarm.Bell = Hud?.Play("FE_TAM_RINGER", at);
        alarm.Left = left;
    }

    private void Calm(StoryAlarm alarm)
    {
        if (GodotObject.IsInstanceValid(alarm.Bell)) alarm.Bell!.QueueFree();
        alarm.Bell = null;
        _alarms.Remove(alarm);
    }

    private void AddTexts()
    {
        var add = _library.Add;
        var wait = _library.Wait;

        add("set_dialog_box_flavor(num)", c => _boxLook = c.Whole());
        add("set_dialog_box_lockout_time(num)", c =>
        {
            float time = c.Number();
            Hud?.Insist(time);
        });
        wait("bring_up_dialog_box_title(num,num,num,...)", c =>
        {
            if (c.First)
            {
                int text = c.Whole();
                bool single = c.Flag();
                int title = c.Whole();
                Question(text == 23 ? Words(175) : Words(title), Compose(text, c, c.Count - 3), !single, c, Words(text).Contains('%'));
                if (single && Var("g_story_active") == 0f) Record(title, text);
                return false;
            }
            return Answered(c);
        });
        wait("bring_up_dialog_box_debug(str,num,str)", c =>
        {
            if (!c.First) return Answered(c);
            string text = c.Text();
            bool single = c.Flag();
            Question(c.Text(), text, !single, c);
            return false;
        });
        add("set_mission_text_box_flavor(num)", c => _textLook = c.Whole());
        add("set_mission_text(num,...)", c =>
        {
            int id = c.Whole();
            if (id == UntieThem && _hero.Player is Sable or Wolverine or Beetle or Electro or Boomerang or Shocker or ShieldAgent or Officer or Mercenary or Gangster or HighRoller or HumanTorch or Octopus) return;
            MissionText = Compose(id, c, c.Count - 1);
            Hud?.Say(MissionText, 1e9f, _textLook);
        });
        add("turn_off_mission_text()", _ =>
        {
            MissionText = "";
            Hud?.Hush();
        });
        add("format_time_string(num)", c => c.Return(Clock(c.Number())));
        add("add_2d_debug_str(vector3d,vector3d,num,str,num)", c =>
        {
            c.Point();
            c.Point();
            c.Number();
            LastEvent = c.Text();
        });

        add("blackscreen_on(num)", c => Darken(true, c.Number()));
        add("blackscreen_off(num)", c => Darken(false, c.Number()));
        add("enable_mini_map(num)", c =>
        {
            bool on = c.Flag();
            if (_screen != null) _screen.MapShown = on;
        });
        add("enable_interface(num)", c => _bare = !c.Flag());

        add("timer_widget_turn_on()", _ => _screen?.ShowClock(true));
        add("timer_widget_turn_off()", _ => _screen?.ShowClock(false));
        add("timer_widget_start()", _ => Tick(true));
        add("timer_widget_stop()", _ => Tick(false));
        add("timer_widget_set_time(num)", c =>
        {
            float time = Math.Clamp(c.Number(), 0f, 3599.9f);
            if (_screen != null) _screen.Clock = time;
        });
        add("timer_widget_get_time()", c => c.Return(_screen?.Clock ?? 0f));
        add("timer_widget_set_count_up(num)", c =>
        {
            bool up = c.Flag();
            if (_screen != null) _screen.Rising = up;
        });
        void Tick(bool on)
        {
            if (_screen != null) _screen.Ticking = on;
        }

        add("distance_race_widget_turn_on()", _ => _screen?.ShowRace(true));
        add("distance_race_widget_turn_off()", _ => _screen?.ShowRace(false));
        add("distance_race_widget_set_types(num,num)", c => _screen?.SetRunners(c.Whole(), c.Whole()));
        add("distance_race_widget_set_hero_pos(num)", c => _screen?.SetRace(c.Number(), null));
        add("distance_race_widget_set_boss_pos(num)", c => _screen?.SetRace(null, c.Number()));
        add("distance_chase_widget_turn_on(num,num)", c => _screen?.ShowChase(true, c.Whole(), c.Whole()));
        add("distance_chase_widget_turn_off()", _ => _screen?.ShowChase(false));
        add("distance_chase_widget_set_pos(num)", c => _screen?.SetChase(c.Number()));
        add("turn_on_boss_health(num,entity)", c => _screen?.ShowBoss(c.Whole(), c.Thing<StoryEntity>()));
        add("turn_off_boss_health()", _ => _screen?.HideBoss());
        add("turn_on_third_party_health(num,entity)", c => _screen?.ShowGuest(c.Whole(), c.Thing<StoryEntity>()));
        add("turn_off_third_party_health()", _ => _screen?.HideGuest());
        add("show_score_widget(num)", c =>
        {
            bool on = c.Flag();
            if (_screen != null) _screen.ScoreShown = on;
        });
        add("set_score_widget_score(num)", c =>
        {
            float score = c.Number();
            if (_screen != null) _screen.Score = score;
        });
        add("show_hotpursuit_indicator(num)", c => Heat = c.Flag() ? Math.Max(1, Heat) : 0);
        add("raise_hotpursuit_indicator_level()", _ => Heat = Heat > 0 ? Math.Min(MostHeat + 1, Heat + 1) : 0);
        wait("bring_up_race_announcer()", c =>
        {
            if (!c.First) return _screen?.Announcing != true;
            _screen?.Announce();
            return false;
        });
        wait("bring_up_medal_award_box(num)", c =>
        {
            if (!c.First) return _screen is not { Medal: >= 0 };
            int medal = c.Whole();
            if (Answer >= 0) return true;
            _screen?.Award(medal);
            return false;
        });

        add("create_threat_assessment_meter()", c =>
        {
            var alarm = new StoryAlarm { Owner = c.Thread.Instance.Module };
            if (_alarms.Count < 4) _alarms.Add(alarm);
            _screen?.Appear();
            c.ReturnThing(alarm);
        });
        add("destroy_threat_assessment_meter(tam)", c =>
        {
            if (c.Thing<StoryAlarm>() is not { } alarm) return;
            Calm(alarm);
            _machine.Forget(alarm);
        });
        add("tam.set_entity(entity)", c =>
        {
            var alarm = c.Thing<StoryAlarm>();
            if (alarm != null && c.Thing<StoryEntity>() is { } someone) (alarm.Of, alarm.Place) = (someone, someone.Place);
        });
        add("tam.set_state(num)", c =>
        {
            var alarm = c.Thing<StoryAlarm>();
            float left = c.Number();
            if (alarm != null && _alarms.Contains(alarm)) Worry(alarm, left);
        });
        add("tam.set_type(num)", _ => { });

        void Shortcut(string name) => add(name, c =>
        {
            var made = new StoryShortcut { Name = c.Text(), Owner = c.Thread.Instance.Module };
            if (name.EndsWith("(str,str)")) made.Handler = c.Text();
            _shortcuts.Add(made);
            c.ReturnThing(made);
        });
        Shortcut("create_debug_menu_entry(str)");
        Shortcut("create_debug_menu_entry(str,str)");
        Shortcut("create_progression_menu_entry(str,str)");
        void Entry(string name, Action<StoryShortcut, ScriptCall> action) => add("debug_menu_entry." + name, c =>
        {
            if (c.Thing<StoryShortcut>() is { } entry) action(entry, c);
        });
        Entry("set_handler(str)", (e, c) => e.Handler = c.Text());
        Entry("set_name(str)", (e, c) => e.Name = c.Text());
        Entry("set_id(num)", (e, c) => e.Id = c.Whole());
        add("debug_menu_entry.get_id()", c => c.Return((float)(c.Thing<StoryShortcut>()?.Id ?? 0)));

        add("create_credits()", _ => { });
        add("destroy_credits()", _ => EndCredits());
        add("play_credits()", _ =>
        {
            if (Credits != null) return;
            Credits = new CreditsRoll(_assets.Mount.TryGet("game://packs/bcfusm.dat", out var file)
                ? Encoding.Latin1.GetString(file.ReadBytes(1 << 20)).TrimEnd('\0').Replace("\r", "").Split('\n') : []);
            Start(_anthem = Sound("FE_MUSIC_CREDITS", null, true), 0f);
        });
        add("stop_credits()", _ => EndCredits());
        add("invoke_pause_menu_unlockables()", _ => UnlockablesWanted?.Invoke());
        foreach (string nothing in new[] { "enable_subtitles()", "disable_subtitles()", "subtitle(num,num,num,num,num,num)" }) add(nothing, _ => { });
        AddSounds();
        AddScenes();
    }

    private const int MostHeat = 6;
    internal int Heat { get; private set; }
    internal CreditsRoll? Credits { get; private set; }
    private StorySound? _anthem;

    private void EndCredits()
    {
        if (Credits == null) return;
        Credits = null;
        if (_anthem is { } music) Stop(music);
        if (_hero.Player is { } hero) hero.Frozen = false;
    }

    private void AdvanceCredits(float step)
    {
        if (Credits is not { } roll) return;
        roll.Advance(step, CreditsRoll.Pushed());
        if (roll.Age > 2f && _hero.Player is { Frozen: false } hero) hero.Frozen = true;
        if (roll.Over) _machine.Raise("CREDITS_FINISHED");
    }

    public event Action? UnlockablesWanted;

    internal static string Clock(float seconds)
    {
        int minutes = (int)(seconds / 60f);
        float rest = seconds - 60 * minutes;
        int whole = (int)rest;
        return $"{minutes}:{whole:00}.{(int)((rest - whole) * 100f):00}";
    }

    private void Question(string title, string text, bool choice, ScriptCall call, bool result = false)
    {
        LastQuestion = text;
        GD.Print($"[Story] {title}: {text}");
        var thread = call.Thread;
        thread.Memory = null;
        bool again = _again && choice && _hero.Player?.Down == true;
        if (choice) _again = false;
        if (again) _city.Restarting();
        if (Hud is not { } hud || Answer >= 0 || again)
        {
            thread.Memory = choice ? Math.Max(0, Answer) : 2;
            _boxLook = 0;
            return;
        }
        if (!choice && (Opening || !result && _boxLook is not (Failed or Completed) && !Frontend.Tips.Boxes))
        {
            hud.Insist(1f);
            thread.Memory = 2;
            _boxLook = 0;
            return;
        }
        hud.Ask(title, text, _boxLook, choice, answer => thread.Memory = answer, true);
        _boxLook = 0;
    }

    private static bool Answered(ScriptCall call)
    {
        if (call.Memory is not int answer) return false;
        call.Return((float)answer);
        return true;
    }

    private void Record(int title, int text)
    {
        int count = (int)Var("gv_message_log_next");
        if (count is < 0 or >= 128) return;
        for (int i = 0; i < count; ++i)
            if ((int)Var("gv_message_log_body", i) == text) return;
        SetVar("gv_message_log_title", title, count);
        SetVar("gv_message_log_body", text, count);
        SetVar("gv_message_log_next", count + 1);
    }

    internal IEnumerable<(string Title, string Text)> Awards()
    {
        for (int i = Math.Min(128, (int)Var("gv_message_log_next")) - 1; i >= 0; --i)
            yield return (Words((int)Var("gv_message_log_title", i)), Words((int)Var("gv_message_log_body", i)));
    }

    public bool Shortcut(string name)
    {
        if (_shortcuts.LastOrDefault(s => !s.Owner.Gone && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { Handler: not "" } entry) return false;
        return _machine.Invoke(entry.Owner, entry.Handler, _machine.IdOf(entry));
    }

    public string[] ShortcutNames() => _shortcuts.Where(s => !s.Owner.Gone).Select(s => s.Name).ToArray();
}
