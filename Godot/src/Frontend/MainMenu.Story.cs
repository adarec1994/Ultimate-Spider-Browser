using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Story;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private enum Row { Goals, Save, Load, Options, Messages, Unlockables, Credits, Leave, Switch, Online, Resume }
    private enum Ask { None, LeaveMission, SeeUnlockables, Overwrite, LoadOver, NewGame, FreeRoam, Told, Join, Notice }
    private enum Entry { Continue, NewGame, FreeRoam, Load, Online, Credits, Options, Quit }
    private readonly Entry[] _entries = [.. Enum.GetValues<Entry>().Where(e => e != Entry.FreeRoam || StoryWanted)];
    private int At(Entry entry) => Array.IndexOf(_entries, entry);

    internal static readonly Color Plain = Color.Color8(200, 200, 200), Idle = Color.Color8(200, 114, 56), Lit = Color.Color8(230, 208, 63), Shut = Color.Color8(128, 128, 128);
    private Row[] _rows = [];
    private Ask _ask;
    private bool _askSecond;
    private bool _asked;
    private string _told = "", _named = "";
    private (string Title, string Text)[] _messages = [];
    private SavedGame? _begin, _shelf;
    private SavedGame?[] _slots = [];
    private int[] _files = [];

    private Story.Story? Tale => _city?.Story;
    private static int Newest => SavedGame.All.FirstOrDefault(-1);
    private static bool StoryWanted => !OS.GetCmdlineUserArgs().Contains("--free-roam");

    private bool Storyless => !StoryWanted || _directCity && _city?.Story == null;
    private bool StoryRuns => !Storyless && !_visiting && !_freeRoam && _city?.Story is { Roams: false };
    private bool Unsaved => StoryRuns || _shelf != null;
    private bool HasStory => Unsaved || Newest >= 0;
    private int RoamSlot => _duo?.Hosting == true ? SavedGame.Party : SavedGame.Roam;

    private Row Chosen => _screen == Screen.Pause && _selection >= 0 && _selection < _rows.Length ? _rows[_selection] : Row.Resume;
    private string ResumeText => _panel.Local("RESUME", _panel.Text(3));
    private bool Paged => _screen is Screen.Goals or Screen.Save or Screen.Messages || _screen == Screen.Load && _inPause;
    private bool OnBar => (Paged || _screen == Screen.Pause) && _selection == _choices.Length - 1;

    private string[]? StoryChoices(Screen screen)
    {
        switch (screen)
        {
            case Screen.Pause when Tale is { } story:
                return StoryRows(story);
            case Screen.Goals:
                return [.. Enumerable.Range(276, 4).Select(_panel.Text), ResumeText];
            case Screen.Messages: case Screen.Message:
                if (screen == Screen.Messages && _screen != Screen.Message) _messages = [.. Tale?.Awards() ?? []];
                return [.. _messages.Select(m => m.Title), ResumeText];
            case Screen.Save: case Screen.Load:
                ReadSlots(screen == Screen.Save);
                string[] rows = [.. _slots.Select(g => g == null ? "NEW SAVE" : g.Name.Length > 0 ? g.Name : UsualName)];
                return _inPause ? [.. rows, ResumeText] : rows;
            default:
                return GalleryChoices(screen);
        }
    }

    private string[] StoryRows(Story.Story story)
    {
        _rows = [Row.Goals, Row.Save, Row.Load, Row.Options, Row.Messages, Row.Unlockables, Row.Credits, Row.Switch, Row.Online, Row.Leave, Row.Resume];
        if (story.Roams) _rows = [.. _rows.Where(r => r != Row.Load)];
        return Array.ConvertAll(_rows, r => r switch
        {
            Row.Goals => _panel.Text(275), Row.Save => _panel.Text(260), Row.Load => _panel.Text(258), Row.Options => _panel.Text(259), Row.Messages => _panel.Text(273),
            Row.Unlockables => _panel.Text(263), Row.Credits => _panel.Text(297), Row.Leave => _panel.Text(story.MayAbort ? 265 : 266), Row.Switch => SelectCharacter, Row.Online => Together, _ => ResumeText
        });
    }

    private bool Closed(Row row) => Tale is not { } story || row switch
    {
        Row.Goals => story.GoalsClosed, Row.Save => !story.MaySave, Row.Unlockables => !story.MayVisit, Row.Switch => !story.CanSwitch, _ => false
    };

    private void Question(Ask ask, bool second = false, string told = "")
    {
        (_ask, _askSecond, _asked, _told) = (ask, second, true, told);
        Refresh();
    }

    private void ReadSlots(bool saves)
    {
        var there = SavedGame.All.Select(s => (File: s, Game: SavedGame.Load(s))).Where(s => s.Game != null).ToList();
        if (saves) there.Insert(0, (-1, null));
        (_files, _slots) = ([.. there.Select(s => s.File)], [.. there.Select(s => s.Game)]);
    }

    private bool AcceptStory()
    {
        if (_ask != Ask.None)
        {
            Answered();
            return true;
        }
        if (Paged && OnBar)
        {
            Sound("FE_MM_BACK");
            PlayCity(false);
            return true;
        }
        switch (_screen)
        {
            case Screen.Pause when Tale is { } story:
                if (Closed(Chosen)) return true;
                Sound(Chosen == Row.Resume ? "FE_MM_BACK" : "FE_MM_ACCEPT");
                switch (Chosen)
                {
                    case Row.Goals: Enter(Screen.Goals); break;
                    case Row.Save when story.Roams: Question(Ask.Told, false, _panel.Text(story.KeepRoam() ? 20 : 25)); break;
                    case Row.Save: Enter(Screen.Save); break;
                    case Row.Load: Enter(Screen.Load); break;
                    case Row.Options: OpenOptions(); break;
                    case Row.Messages: Enter(Screen.Messages); break;
                    case Row.Credits: Enter(Screen.Credits); break;
                    case Row.Unlockables when story.MustAbort: Question(Ask.SeeUnlockables, true); break;
                    case Row.Unlockables: OpenUnlockables(); break;
                    case Row.Leave when story.MayAbort: Question(Ask.LeaveMission, true); break;
                    case Row.Leave: ReturnFromCity(); break;
                    case Row.Switch: OpenCharacters(); break;
                    case Row.Online: OpenOnline(); break;
                    default: PlayCity(false); break;
                }
                return true;
            case Screen.Goals:
                return true;
            case Screen.Messages:
                if (_messages.Length == 0) return true;
                Sound("FE_MM_ACCEPT");
                Enter(Screen.Message, _selection);
                return true;
            case Screen.Message:
                Sound("FE_MM_BACK");
                Enter(Screen.Messages, _selection);
                return true;
            case Screen.Save:
                Sound("FE_MM_ACCEPT");
                if (_files[_selection] >= 0) Question(Ask.Overwrite, true);
                else Store(SavedGame.Next, 20);
                return true;
            case Screen.Load:
                if (_slots.Length == 0 || _slots[_selection] == null) return true;
                Sound("FE_MM_ACCEPT");
                if (Unsaved) Question(Ask.LoadOver, true);
                else Begin(_slots[_selection]);
                return true;
        }
        return AcceptGallery();
    }

    private bool BackStory()
    {
        if (_ask != Ask.None)
        {
            Sound("FE_MM_BACK");
            if (Telling) Answered();
            else _ask = Ask.None;
            Refresh();
            return true;
        }
        switch (_screen)
        {
            case Screen.Goals: case Screen.Save: case Screen.Messages: case Screen.Load when _inPause:
                Sound("FE_MM_BACK");
                Enter(Screen.Pause, Math.Max(0, Array.IndexOf(_rows, _screen switch { Screen.Goals => Row.Goals, Screen.Save => Row.Save, Screen.Load => Row.Load, _ => Row.Messages })));
                return true;
            case Screen.Message:
                Sound("FE_MM_BACK");
                Enter(Screen.Messages, _selection);
                return true;
        }
        return BackGallery();
    }

    private void Answered()
    {
        var (ask, no) = (_ask, _askSecond);
        _ask = Ask.None;
        Sound("FE_MM_ACCEPT");
        if (ask == Ask.Told)
        {
            if (_inPause) Enter(Screen.Pause, Math.Max(0, Array.IndexOf(_rows, _screen == Screen.Load ? Row.Load : Row.Save)));
            else Enter(Screen.Menu, At(Entry.Load));
            return;
        }
        Refresh();
        if (ask == Ask.Notice || no) return;
        switch (ask)
        {
            case Ask.LeaveMission:
                Tale?.Abort();
                PlayCity(false);
                break;
            case Ask.SeeUnlockables:
                Tale?.LeaveForUnlockables();
                PlayCity(false);
                break;
            case Ask.Overwrite: Store(_files[_selection], 23); break;
            case Ask.LoadOver: Begin(_slots[_selection]); break;
            case Ask.NewGame: NameNew(); break;
            case Ask.FreeRoam: Roam(); break;
            case Ask.Join: _afterwards?.Invoke(); break;
        }
    }

    private void Store(int file, int done)
    {
        bool kept = Tale?.Keep().Store(file) == true;
        _choices = StoryChoices(_screen) ?? [];
        _selection = Math.Max(0, Array.IndexOf(_files, file));
        Question(Ask.Told, false, _panel.Text(kept ? done : 25));
    }

    private void Roam()
    {
        if (_city is { Loaded: true, Story: { } story } city && !(_freeRoam && city.RoamSlot == RoamSlot))
        {
            if (StoryRuns && story.MaySave) _shelf = story.Keep();
            if (!_graphics.DistanceWaits || _directCity) city.Restart(SavedGame.Load(RoamSlot), true, RoamSlot);
            else DropSession();
        }
        else if (!_freeRoam && _session != null && !Storyless)
        {
            _session.QueueFree();
            (_session, _world, _city) = (null, null, null);
        }
        _freeRoam = true;
        PlayCity(false);
    }

    private void Continue()
    {
        if (Storyless || StoryRuns) PlayCity(false);
        else if ((_shelf ?? (Newest is >= 0 and var newest ? SavedGame.Load(newest) : null)) is { } saved) Begin(saved);
    }

    private void Begin(SavedGame? saved, string name = "")
    {
        (_freeRoam, _shelf, _named) = (false, null, name);
        if (_city is { Loaded: true, Story: not null } && !_graphics.DistanceWaits)
        {
            _city.Named = _named;
            _city.Restart(saved);
            PlayCity(false);
            return;
        }
        _begin = saved;
        PlayCity(true);
    }

    private bool Boxed => _ask is Ask.Overwrite or Ask.LoadOver or Ask.NewGame or Ask.FreeRoam or Ask.Told or Ask.Join or Ask.Notice;

    private void Print(string text, Vector2 at, float scale, Color color, bool title = false, int side = 0, int up = 0, float width = 0f, float step = 0f)
    {
        var font = title ? _panel.Title : _panel.Body;
        float tall = (title ? 34f : 24f) * scale;
        if (step <= 0f) step = tall;
        var lines = font.Lines(text, width / scale);
        float y = at.Y - (up < 0 ? 0f : up > 0 ? step * lines.Count : 0.5f * step * lines.Count) + 0.5f * (step - tall);
        foreach (string line in lines)
        {
            float x = side < 0 ? at.X : at.X - font.Width(line) * scale * (side > 0 ? 1f : 0.5f);
            font.Write(this, line, new Vector2(x, y), scale, color, false, 4096f);
            y += step;
        }
    }

    private string Stamp(SavedGame? game)
    {
        if (game == null) return "-- --- ---- - --:--:--";
        var day = Time.GetDatetimeDictFromUnixTime(game.When + Time.GetTimeZoneFromSystem()["bias"].AsInt64() * 60);
        long played = Math.Min((long)game.Played, 99 * 3600 + 59 * 60 + 59);
        return $"{day["day"].AsInt32():00} {_panel.Text(436 + Math.Clamp(day["month"].AsInt32(), 1, 12))} {day["year"].AsInt32():0000} - {played / 3600:00}:{played / 60 % 60:00}:{played % 60:00}";
    }
}
