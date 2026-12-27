using Godot;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Story;
using System;
using System.Globalization;

namespace SpiderBrowser.Frontend;

public partial class MainMenu
{
    private const string Game = "Ultimate Spider-Man", DiscordSetting = "discord/application_id";
    private const string JoinMark = "usm:join:", AskMark = "usm:ask:", HandleFormat = "x16";
    private const float TellEvery = 1f, FeatEvery = 40f;
    private static readonly long s_began = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static readonly bool IsScripted = Engine.GetMainLoop()?.GetScript().VariantType is Variant.Type.Object;

    private Discord? _discord;
    private float _tellIn, _featIn;
    private string _feat = "", _trouble = "";
    private bool? _onDiscord;
    private ulong _invited;
    private string? _invitedId;

    private static string DiscordApplication => ProjectSettings.GetSetting(DiscordSetting, "").AsString().Trim();

    private bool OnDiscord
    {
        get
        {
            if (_onDiscord is { } known) return known;
            using var file = new ConfigFile();
            file.Load(OnlineFile);
            return (_onDiscord = file.GetValue("online", "discord", true).AsBool()).Value;
        }
        set
        {
            _onDiscord = value;
            using var file = new ConfigFile();
            file.Load(OnlineFile);
            file.SetValue("online", "discord", value);
            file.Save(OnlineFile);
            _tellIn = 0f;
        }
    }

    private string DiscordHint => DiscordApplication.Length == 0 ? "NO DISCORD APPLICATION ID IS SET IN THE PROJECT"
        : _trouble.Length > 0 ? $"DISCORD: {_trouble.ToUpperInvariant()}" : OnDiscord ? "FRIENDS SEE WHAT YOU ARE DOING AND CAN JOIN YOU" : "NOTHING IS SHOWN ON DISCORD";

    private void UpdatePresence(float dt)
    {
        Invited();
        _featIn -= dt;
        if ((_tellIn -= dt) > 0f) return;
        _tellIn = TellEvery;
        if (IsScripted || !OnDiscord || DiscordApplication is not { Length: > 0 } application || OS.HasFeature("mobile") || OS.HasFeature("web"))
        {
            HangUp();
            return;
        }
        if (_discord == null)
        {
            Launcher.Register(application);
            _discord = new Discord(application);
            TreeExiting += HangUp;
        }
        _discord.Show(Now());
        if (_discord.NextJoin() is { } join) TakeInvitation(join);
        if (_discord.Trouble is not { } trouble || trouble == _trouble) return;
        _trouble = trouble;
        GD.Print($"[Discord] {trouble}");
    }

    private void HangUp()
    {
        if (_discord == null) return;
        TreeExiting -= HangUp;
        _discord.Dispose();
        _discord = null;
    }

    private Activity Now()
    {
        var (doing, picture) = Doing();
        if (_featIn <= 0f || _feat.Length == 0)
        {
            _featIn = FeatEvery;
            _feat = Feats.Of(_city is { Loaded: true } ? _city : null, _city == null && Newest is >= 0 and var newest ? SavedGame.Load(newest) : null, _feat);
        }
        bool plays = _city is { Loaded: true } && (_screen == Screen.City || _inPause);
        string about = _feat.Length > 0 ? _feat : Game;
        if (!plays) return new Activity(doing, OnlineNow == OnlineState.Hosting ? "Hosting a game" : "", picture, about, "", "", s_began, Gathered());
        var role = _city!.Role;
        var suit = Known(role, _city.Worn(role));
        string who = Spoken(role.Title), wears = suit == role.Suits[0] || role == HeroRole.Spider && suit == HeroCostume.Default(false) ? "" : Spoken(SuitName(suit));
        string face = wears.Length > 0 ? "suit_" + Bare(suit).ToLowerInvariant() : "hero_" + role.Name.ToLowerInvariant();
        return new Activity(doing, $"Playing as {who}", picture.Length > 0 ? picture : "roam_" + role.Name.ToLowerInvariant(), about, face, wears.Length > 0 && !wears.Equals(who, StringComparison.OrdinalIgnoreCase) ? $"{who}: {wears}" : who, s_began, Gathered());
    }

    private static string Bare(HeroCostume suit) => suit.Pack.Replace("_COSTUME", "", StringComparison.OrdinalIgnoreCase);
    private static HeroCostume Known(HeroRole role, HeroCostume suit) => Array.Find(role.Suits, s => Bare(s).Equals(Bare(suit), StringComparison.OrdinalIgnoreCase)) ?? suit;

    private static string Spoken(string title)
    {
        string said = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(title.ToLowerInvariant());
        return said.Replace("Spider-man", "Spider-Man").Replace("Spider-gwen", "Spider-Gwen").Replace(" The ", " the ");
    }

    private (string Doing, string Picture) Doing()
    {
        const string Usual = "title";
        if (_inPause && _screen is not Screen.Loading)
            return _screen switch
            {
                Screen.Characters => ("Choosing a character", ""),
                Screen.Unlockables or Screen.Gallery or Screen.Art => ("Looking through the unlockables", ""),
                Screen.Credits => ("Watching the credits", Usual),
                _ => InCity() is var (doing, picture) ? ($"{doing} (paused)", picture) : default
            };
        return _screen switch
        {
            Screen.Legal or Screen.Film or Screen.Reveal => ("Starting the game", Usual),
            Screen.Options when Online => OnlineNow switch
            {
                OnlineState.Hosting => ("Waiting for friends to join", Usual),
                OnlineState.Joining => ("Joining a friend's game", Usual),
                _ => ("Looking for a multiplayer game", Usual)
            },
            Screen.Options or Screen.ConfirmDisplay => ("Changing the options", Usual),
            Screen.Load => ("Choosing a save", Usual),
            Screen.Credits => ("Watching the credits", Usual),
            Screen.Loading => (OnlineNow == OnlineState.Joined ? $"Joining {_duo!.Party.Game?.Host}'s game" : "On the way to New York", "city"),
            Screen.City => InCity(),
            _ => ("In the title menu", Usual)
        };
    }

    private (string Doing, string Picture) InCity()
    {
        if (_city is not { } city) return ("In New York", "city");
        string where = city.Whereabouts, roams = where.Length > 0 ? $"Free roaming in {where}" : "Free roaming";
        if (city.Tokens?.Racing == true && city.Story == null) return ("Racing for a medal", "race");
        if (city.Story is not { Echoes: false } story)
            return OnlineNow == OnlineState.Joined && _duo!.Party.Game is { Campaign: "STORY", Host: var host } ? ($"Playing {host}'s story", "city") : (roams, "");
        var mission = story.Missions.Current;
        if (mission != null && Chapters.Of(mission.Script) is { } chapter)
            return ($"Chapter {Chapters.Place(chapter)}: {chapter.Title}", Chapters.Cover(chapter));
        if (story.Busy) return ("Watching a cutscene", "");
        if (mission != null && Chapters.Deed(mission.Script) is { } deed) return (deed.Doing, deed.Picture);
        return (roams, "");
    }

    private Gathering? Gathered()
    {
        if (OnlineNow is not (OnlineState.Hosting or OnlineState.Joined) || _duo!.Party.Game is not { } game) return null;
        string number = game.Handle.ToString(HandleFormat, CultureInfo.InvariantCulture);
        string join = game.Players >= game.Most ? "" : game.Seen switch
        {
            Seen.Everyone when game.Id.Length > 0 => JoinMark + game.Id, Seen.Everyone or Seen.ById => AskMark + number, _ => ""
        };
        return new Gathering("usm:" + number, Math.Max(1, game.Players), game.Most, join);
    }

    private void TakeInvitation(string secret)
    {
        if (secret.StartsWith(JoinMark, StringComparison.Ordinal) && GameId.Read(secret[JoinMark.Length..]) is { } id) (_invited, _invitedId) = (GameId.Handle(id), id);
        else if (secret.StartsWith(AskMark, StringComparison.Ordinal) && ulong.TryParse(secret[AskMark.Length..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong handle)) (_invited, _invitedId) = (handle, null);
        else return;
        GD.Print("[Discord] Invited to a game.");
    }

    private void Invited()
    {
        if (_invited == 0 || _ask != Ask.None || _typing.Length > 0 || _catching.Length > 0) return;
        switch (_screen)
        {
            case Screen.Legal or Screen.Film: StartTitle(); return;
            case Screen.Reveal or Screen.Title: Enter(Screen.Menu, At(Entry.Online)); return;
            case Screen.Loading or Screen.Error or Screen.ConfirmDisplay: return;
            case Screen.City when _city?.Map?.Up == true || _city?.Hud?.Darkens == true || _city?.Hud?.Growing == true || _city?.Story?.MayPause == false: return;
        }
        ulong handle = _invited;
        _invited = 0;
        Pair();
        if (OnlineNow is OnlineState.Hosting or OnlineState.Joined && _duo!.Party.Game?.Handle == handle) return;
        if (_screen == Screen.City) PauseCity();
        CloseStage();
        OpenOnline();
        if (_invitedId == null && DisplayServer.ClipboardGet() is { Length: < 32 } copied && GameId.Read(copied) is { } id && GameId.Handle(id) == handle) _invitedId = id;
        if (_invitedId is not { } game)
        {
            Notice("THIS GAME CAN ONLY BE JOINED WITH ITS ID.\nCOPY THE ID FROM YOUR FRIEND, THEN PICK JOIN BY ID.");
            return;
        }
        _invitedId = null;
        void Go()
        {
            if (OnlineNow is OnlineState.Hosting or OnlineState.Joined)
            {
                bool visiting = OnlineNow == OnlineState.Joined;
                _duo!.Leave();
                if (visiting && _city != null) _city.Visiting = false;
            }
            (_duo!.Party.PlayerName, _duo.Party.Wish) = (_playerName, Duo.PartOf(Guests[_part]));
            _duo.Party.JoinById(game);
            _onlineTurned = true;
        }
        if (_directCity && Tale != null) Notice("START FROM THE MAIN MENU TO JOIN A STORY GAME.");
        else if (_city == null && OnlineNow is OnlineState.Alone or OnlineState.Joining) Go();
        else
        {
            _afterwards = Go;
            bool loses = _city?.Story is { Roams: false, Echoes: false };
            Question(Ask.Join, false, "JOIN YOUR FRIEND'S GAME?" + (OnlineNow == OnlineState.Hosting ? "\nTHE GAME YOU ARE HOSTING ENDS." : "") + (loses ? "\nANYTHING YOU HAVE NOT SAVED IS LOST." : ""));
        }
    }
}
