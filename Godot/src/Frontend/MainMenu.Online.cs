using Godot;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Linq;
using System.Net;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string OnlinePage = "Online", OnlineFile = "user://online.cfg", Together = "MULTIPLAYER";
    private const int MostServers = 8;
    private static readonly string[] Audience = ["EVERYONE", "ONLY WITH THE ID", "THIS NETWORK"];

    private Duo? _duo;
    private ChatBox? _chat;
    private string _playerName = "", _typing = "", _typed = "", _late = "";
    private int _audience, _part;
    private static readonly HeroRole[] Guests = [.. HeroRole.All.Where(r => r.Joins)];
    private ulong _copied;
    private bool Copied => Time.GetTicksMsec() < _copied;
    private ulong[] _servers = [];
    private bool _onlineTurned, _visiting;
    private Action? _afterwards;
    private OnlineState _wasOnline;

    private bool Online => _screen == Screen.Options && _page == OnlinePage;
    private OnlineState OnlineNow => _duo?.Party.State ?? OnlineState.Alone;
    private bool Telling => _ask is Ask.Told or Ask.Notice;

    private Duo Pair()
    {
        if (_duo != null) return _duo;
        using var file = new ConfigFile();
        file.Load(OnlineFile);
        string name = Packets.Clean(file.GetValue("online", "name", "").AsString(), Packets.LongestName);
        _playerName = name.Length > 0 ? name : $"WEB-HEAD {GD.RandRange(100, 999)}";
        _audience = Math.Clamp(file.GetValue("online", "audience", 0).AsInt32(), 0, Audience.Length - 1);
        _part = Math.Clamp(file.GetValue("online", "part", 0).AsInt32(), 0, Guests.Length - 1);
        if (name.Length == 0) KeepOnline();
        _duo = new Duo(_playerName);
        _duo.Party.Changed += () => _onlineTurned = true;
        _duo.Party.Ended += Parted;
        _chat = new ChatBox { Send = text => _duo?.Write(text, _city is { Loaded: true } city ? city.HeroTitle(city.HeroName) : "") == true, MayBegin = MayChat };
        AddChild(_chat);
        _duo.Joined += who => _city?.Hud?.Say($"{who} JOINED THE GAME", 4f, always: true);
        _duo.Left += who => { if (OnlineNow is OnlineState.Hosting or OnlineState.Joined) _city?.Hud?.Say($"{who} LEFT THE GAME", 4f, always: true); };
        return _duo;
    }

    private bool MayChat(bool enter)
    {
        if (_typing.Length > 0 || _catching.Length > 0 || _screen == Screen.Loading) return false;
        if (!enter) return true;
        return _screen == Screen.City && _city is { Hud.Asking: false, Map: not { Up: true }, Hero: not { RaceLocked: true } } city && city.Tale is not { Busy: true };
    }

    private void KeepOnline()
    {
        using var file = new ConfigFile();
        file.Load(OnlineFile);
        file.SetValue("online", "name", _playerName);
        file.SetValue("online", "audience", _audience);
        file.SetValue("online", "part", _part);
        file.Save(OnlineFile);
    }

    private void OpenOnline()
    {
        Pair();
        (_page, _typing) = (OnlinePage, "");
        Enter(Screen.Options);
    }

    private void UpdateOnline(float dt)
    {
        UpdatePresence(dt);
        if (_duo == null) return;
        _duo.Party.Browse(Online && OnlineNow is OnlineState.Alone or OnlineState.Joining);
        bool inside = _city is { Loaded: true } && (_screen == Screen.City || _inPause);
        if (_duo.Hosting && _city is { Loaded: true } city) _duo.Party.Describe(city.Story is { Roams: false } ? "STORY" : "FREE ROAM", city.HeroTitle(city.HeroName));
        else if (_duo.Hosting && _city == null) _duo.Party.Describe(StoryWanted ? "STORY" : "FREE ROAM", "IN THE MENU");
        _duo.Update(_city, inside, _screen == Screen.City, dt);
        bool online = OnlineNow is OnlineState.Hosting or OnlineState.Joined;
        if (!online && _duo.Chat.Count > 0) _duo.Chat.Clear();
        if (_chat != null) _chat.Crowd = _city?.PartnerCount > 1;
        _chat?.Update(online ? _duo.Chat : null, !_duo.Paired, _screen == Screen.City, _screen is not (Screen.Loading or Screen.Legal or Screen.Film), dt);
        if (OnlineNow == OnlineState.Joined && _city is { WantsTale: true, StoryMode: false, Loaded: true } && _screen == Screen.City) Visit();
        if (OnlineNow != _wasOnline)
        {
            _wasOnline = OnlineNow;
            if (_wasOnline == OnlineState.Joined) Visit();
            else if (_wasOnline != OnlineState.Joining && _city != null) _city.Visiting = false;
        }
        if (!_onlineTurned) return;
        _onlineTurned = false;
        if (!Online) return;
        string key = OptionKey;
        _choices = TurnOptions();
        _selection = Math.Clamp(OptionAt(key), 0, _choices.Length - 1);
        Refresh();
    }

    private void SetOnlineRows()
    {
        var state = OnlineNow;
        bool alone = state == OnlineState.Alone, paired = state is OnlineState.Hosting or OnlineState.Joined;
        var listings = alone ? _duo!.Party.Listings.Take(MostServers).ToArray() : [];
        _servers = [.. listings.Select(l => l.Game.Handle)];
        foreach (var row in Options.All(OnlinePage))
        {
            row.Visible = row.Option switch
            {
                "online:name" or "online:part" or "online:audience" or "online:host" or "online:join" => alone,
                "online:none" => alone && listings.Length == 0,
                "online:id" or "online:players" => paired,
                "online:play" => state == OnlineState.Hosting && !_inPause,
                "online:roam" => state == OnlineState.Hosting && !_inPause && !Storyless,
                "online:new" => state == OnlineState.Hosting && !_inPause && !Storyless && HasStory,
                "online:stop" => !alone,
                var key when key.StartsWith("server:") => int.Parse(key[7..]) < listings.Length,
                _ => true
            };
            if (row.Option.StartsWith("server:") && row.Visible) row.Caption = listings[int.Parse(row.Option[7..])].Game.Title.ToUpperInvariant();
            if (row.Option == "online:play") row.Caption = Storyless ? "START PLAYING" : HasStory ? "CONTINUE STORY" : "START STORY";
            if (row.Option == "online:stop") row.Caption = state switch { OnlineState.Hosting => "STOP HOSTING", OnlineState.Joining => "CANCEL", _ => "LEAVE GAME" };
        }
    }

    private Listing? ServerAt(string key) => key.StartsWith("server:") && int.Parse(key[7..]) is var at && at < _servers.Length
        ? _duo!.Party.Listings.FirstOrDefault(l => l.Game.Handle == _servers[at]) : null;

    private (string Value, bool Open) ReadOnline(string key)
    {
        if (_typing == key) return (_typed + "_", true);
        var game = _duo!.Party.Game;
        return key switch
        {
            "online:name" => (_playerName, true),
            "online:audience" => (Audience[_audience], true),
            "online:part" => (Guests[_part].Title, true),
            "online:id" => (Copied ? "COPIED!" : game?.Id ?? "", true),
            "online:players" => ($"{string.Join(" + ", _duo.Party.Players)}", true),
            "online:none" => ("", false),
            _ when ServerAt(key) is { } server => ($"{server.Game.Players}/{server.Game.Most}   {server.Ping} MS", server.Game.Players < server.Game.Most),
            _ => ("", true)
        };
    }

    private string OnlineHint => _typing == "online:name" ? "TYPE A NAME, THEN PRESS ENTER"
        : _typing == "online:join" ? "TYPE OR PASTE THE ID OR ADDRESS, THEN PRESS ENTER"
        : OnlineNow == OnlineState.Joining ? "JOINING..."
        : OptionKey switch
        {
            "online:audience" => _audience == 2 ? "LEFT / RIGHT TO ADJUST" : "WHOEVER JOINS OR FINDS YOUR GAME CAN SEE YOUR IP ADDRESS",
            "online:id" => Copied ? "NOW PASTE IT TO YOUR FRIENDS" : "CLICK TO COPY THE ID FOR YOUR FRIENDS",
            "online:name" => "WHAT THE OTHER PLAYERS SEE YOU AS",
            "online:host" when _inPause && _city?.Story is { Roams: true } && _city.RoamSlot == SavedGame.Roam => "MULTIPLAYER FREE ROAM HAS ITS OWN SAVE. YOURS IS KEPT AS IT IS",
            "online:roam" => "THE OPEN CITY WITH YOUR FRIENDS. IT HAS A SAVE OF ITS OWN",
            "online:host" => "UP TO THREE PLAYERS. YOU ARE SPIDER-MAN, YOUR FRIENDS ARE GWEN AND MILES",
            "online:part" => "WHO YOU PLAY IN A FRIEND'S GAME. IF TAKEN, YOU GET THE OTHER ONE",
            "online:new" => "PLAY THE STORY TOGETHER FROM THE BEGINNING",
            "online:play" when !Unsaved && Newest >= 0 => "PLAY ON TOGETHER FROM YOUR NEWEST SAVE",
            "online:play" => "FRIENDS CAN JOIN AT ANY TIME",
            var key when ServerAt(key) is { } server => server.Game.Players >= server.Game.Most ? "THIS GAME IS FULL" : $"{server.Game.Host}   {server.Game.Campaign}   {server.Game.Area}",
            _ => OnlineNow switch
            {
                OnlineState.Hosting => _duo!.Other.Length > 0 ? $"PLAYING WITH {_duo.Other}" : "WAITING FOR A PLAYER TO JOIN",
                OnlineState.Joined => $"PLAYING WITH {_duo!.Other}",
                _ => "LOOKING FOR GAMES..."
            }
        };

    private bool AdjustOnline(int by)
    {
        if (OptionKey == "online:part") _part = Mathf.PosMod(_part + by, Guests.Length);
        else if (OptionKey == "online:audience") _audience = Mathf.PosMod(_audience + by, Audience.Length);
        else return false;
        KeepOnline();
        return true;
    }

    private void AcceptOnline()
    {
        string key = OptionKey;
        if (key == "online:none") return;
        Sound("FE_MM_ACCEPT");
        switch (key)
        {
            case "online:name": (_typing, _typed) = (key, _playerName); break;
            case "online:join":
                string copied = DisplayServer.ClipboardGet();
                (_typing, _typed) = (key, copied.Length < 32 ? GameId.Read(copied) ?? "" : "");
                break;
            case "online:audience" or "online:part": Adjust(1); break;
            case "online:host": HostGame(); break;
            case "online:id" when _duo!.Party.Game?.Id is { Length: > 0 } id:
                DisplayServer.ClipboardSet(id);
                _copied = Time.GetTicksMsec() + 1500;
                break;
            case "online:play": PlayHosted(); break;
            case "online:roam" when StoryRuns && !_city!.Story!.MaySave: Question(Ask.FreeRoam, true, "THE STORY CANNOT BE KEPT AT THIS POINT.\nGO TO FREE ROAM ANYWAY?"); return;
            case "online:roam": Roam(); return;
            case "online:new" when Unsaved: Question(Ask.NewGame, true); return;
            case "online:new": Begin(null); return;
            case "online:stop":
                bool visiting = OnlineNow == OnlineState.Joined;
                _duo!.Leave();
                if (visiting && _city != null) _city.Visiting = false;
                break;
            default:
                if (ServerAt(key) is { } server && server.Game.Players < server.Game.Most) Join(() => _duo!.Party.Join(server));
                break;
        }
        Refresh();
    }

    private bool StoryBeaten => _city?.Story?.Finished ?? Enumerable.Range(0, SavedGame.Slots).Any(s => SavedGame.Load(s)?.Finished == true);

    private void HostGame()
    {
        _duo!.Party.PlayerName = _playerName;
        _duo.Host($"{_playerName}'S GAME", (Seen)_audience);
        if (_city is { Loaded: true } city)
        {
            city.DefaultToSpidey(StoryBeaten);
            if (_duo.Hosting && city is { Story.Roams: true, RoamSlot: SavedGame.Roam }) city.Restart(SavedGame.Load(SavedGame.Party), true, SavedGame.Party, true);
        }
        _onlineTurned = true;
    }

    private void PlayHosted()
    {
        if (_city == null && Storyless || !Storyless && !HasStory) Begin(null);
        else Continue();
    }

    private void Join(Action join)
    {
        (_duo!.Party.PlayerName, _duo.Party.Wish) = (_playerName, Duo.PartOf(Guests[_part]));
        if (_directCity && Tale != null) Notice("START FROM THE MAIN MENU TO JOIN A STORY GAME.");
        else if (_city?.Story is null or { Roams: true }) join();
        else
        {
            _afterwards = join;
            Question(Ask.Join, true, "LEAVE YOUR GAME AND JOIN?\nANYTHING YOU HAVE NOT SAVED IS LOST.");
        }
    }

    private bool _tells;
    private bool HostTells => _duo?.Party.Game?.Campaign is "STORY" or "FREE ROAM" || _city?.WantsTale == true;

    private void Visit()
    {
        _typing = "";
        _visiting = true;
        if (_city is { Story: null, Loaded: true } && (_city.StoryMode || !HostTells) && _city.BeVisitor(_duo!.Part))
        {
            if (_screen != Screen.City) PlayCity(false);
            return;
        }
        _tells = HostTells;
        DropSession();
        _freeRoam = true;
        PlayCity(false);
    }

    private void DropSession()
    {
        if (_session == null) return;
        if (_inPause) SpiderBrowser.Story.Mixer.GoOn(GetTree());
        _inPause = false;
        _city?.FarewellPartners();
        _session.QueueFree();
        (_session, _world, _city) = (null, null, null);
    }

    private void Parted(string why)
    {
        if (_city != null) _city.Visiting = false;
        if (_screen == Screen.City && _city?.Hud is { } hud) hud.Ask(Together, why.ToUpperInvariant());
        else if (_screen == Screen.Loading) _late = why;
        else if (_screen != Screen.City) Notice(why.ToUpperInvariant());
        _onlineTurned = true;
    }

    private void Notice(string text) => Question(Ask.Notice, false, text);

    private bool TypeOnline(InputEvent e)
    {
        if (_typing.Length == 0) return false;
        if (!Online)
        {
            _typing = "";
            return false;
        }
        if (e is not InputEventKey { Pressed: true } key) return e is InputEventKey;
        switch (key.Keycode)
        {
            case Key.Escape: (_typing, _typed) = ("", ""); break;
            case Key.Backspace: _typed = _typed.Length > 0 ? _typed[..^1] : ""; break;
            case Key.V when key.CtrlPressed: Append(DisplayServer.ClipboardGet()); break;
            case Key.Enter or Key.KpEnter: Typed(); break;
            default:
                if (!key.CtrlPressed && key.Unicode is >= 32 and < 127) Append(((char)key.Unicode).ToString());
                break;
        }
        Refresh();
        return true;
    }

    private void Append(string text)
    {
        text = new string([.. text.Where(c => c is >= ' ' and < (char)127)]);
        _typed = _typed + text is var all && all.Length > Packets.LongestName ? all[..Packets.LongestName] : _typed + text;
    }

    private void Typed()
    {
        var (key, text) = (_typing, _typed.Trim());
        (_typing, _typed) = ("", "");
        Sound("FE_MM_ACCEPT");
        if (key == "online:name")
        {
            text = Packets.Clean(text, Packets.LongestName);
            if (text.Length == 0) return;
            _playerName = text;
            KeepOnline();
            return;
        }
        if (text.Length == 0) return;
        if (GameId.Read(text) is { } id) Join(() => _duo!.Party.JoinById(id));
        else if (text.Contains('.') && IPEndPoint.TryParse(text, out var at) && at.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            Join(() => _duo!.Party.JoinAt(at.Port == 0 ? new IPEndPoint(at.Address, Party.FirstPort) : at));
        else Notice("THAT IS NOT A GAME ID OR ADDRESS.\nAN ID LOOKS LIKE K7QM-2XWD-9RTA.");
    }
}
