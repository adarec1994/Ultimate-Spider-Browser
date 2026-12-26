using Godot;
using SpiderBrowser.Frontend;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class TokenGame
{
    private static readonly Color Gold = new("ffdc5d"), Paper = new("fff9ee"), Ink = new("100f18");
    private static readonly int[] Picked = [495, 489, 496], Complete = [491, 490, 493];
    private static readonly int[] Hint = [0, 677, 679, 678, 681, 683, 682];
    private static readonly string[] MedalImages = ["", "bronze", "silver", "gold", "ultimate"];
    private static string Clock(float seconds) =>
        seconds > 0 ? $"{(int)seconds / 60}:{seconds % 60:00.00}" : "--:--.--";

    private static string Format(string template, string slot, params string[] args)
    {
        foreach (string arg in args)
        {
            int at = template.IndexOf(slot, StringComparison.Ordinal);
            if (at >= 0) template = template.Remove(at, slot.Length).Insert(at, arg);
        }
        return template;
    }

    private void Picture(Control c, string image, Rect2 area, float alpha = 1)
    {
        if (Art(image) is { } tex) c.DrawTextureRect(tex, area, false, new Color(Colors.White, alpha));
    }

    private void Box(Control c, Rect2 area, string gradient)
    {
        c.DrawRect(area.Grow(4), Ink);
        c.DrawRect(area.Grow(2), new Color("bdb9b7"));
        c.DrawRect(area, Ink);
        Picture(c, gradient, area.Grow(-2), 0.87f);
    }

    private static void Label(Control c, MenuFont font, string line, float x, float y,
        float scale, float max, Color color, bool center = true)
    {
        font.Write(c, line, new Vector2(x+1, y+1), scale, Ink, center, max);
        font.Write(c, line, new Vector2(x, y), scale, color, center, max);
    }

    private void Notice(Control c, MenuPanel p, string text, bool reward = false)
    {
        Box(c, new Rect2(47, 363, 386, 60), reward ? "i_gradient_reward" : "i_gradient_hints");
        Picture(c, "spider_knockout", new Rect2(22, 345, 50, 44), 0.94f);
        string[] lines = text.Split("\\n", StringSplitOptions.TrimEntries);
        float y = 385 - 9 * (lines.Length - 1);
        foreach (string line in lines)
        {
            Label(c, p.Body, line, 240, y, 0.91f, 362, y < 385 ? Gold : Paper);
            y += 18;
        }
    }

    internal bool ShowingHud => _playing && (_race != null || _near != null || _notice > 0 || _tracked != null);

    internal void DrawHud(Control c, MenuPanel p, Transform2D page)
    {
        if (!ShowingHud || Duelling) return;
        if (_race is { } race)
        {
            if (_result) { DrawResult(c, p, race); return; }
            var gate = race.Gates[Math.Min(_gate, race.Gates.Length - 1)];
            Arrow(c, p, gate.Center, OwnTint(race, gate.Kind));
            if (race.Storm)
            {
                float torch = Math.Clamp(_rivalDistance / Math.Max(1, _rivalLength), 0, 1);
                float hero = Racer(race, 0);
                var friend = _shared?.Partner is { Shown: true } ally ? ally.Role : null;
                var self = _hero.City?.Role ?? Player.HeroRole.Spider;
                c.DrawSetTransformMatrix(Transform2D.Identity);
                bool drawn = _hero.City?.Hud?.DrawRacers(c, page, float.MaxValue, self.Symbiote ? "venom" : "spidey", "torch", hero, torch, self, friend, friend == null ? 0f : Racer(race, 1)) == true;
                c.DrawSetTransformMatrix(page);
                if (!drawn)
                {
                    c.DrawRect(new Rect2(350, 69, 226, 26), Ink);
                    c.DrawRect(new Rect2(350, 71, torch * 226, 9), new Color("f79029"));
                    c.DrawRect(new Rect2(350, 84, hero * 226, 9), new Color("c32129"));
                    Picture(c, "i_rm_burst", new Rect2(535, 50, 64, 64));
                    Picture(c, "i_rm_torch_icon", new Rect2(315 + torch * 226, 36, 70, 70));
                    Picture(c, "i_dm_spider_icon", new Rect2(315 + hero * 226, 58, 70, 70));
                }
            }
            float timer = race.Storm ? 265 : 320, room = race.Storm ? 118 : 140;
            Box(c, new Rect2(timer - room / 2, 47, room, 52), "i_gradient_text");
            Label(c, p.Title, Clock(Math.Max(0.001f, _elapsed)), timer, 44, 0.67f, 116, Paper);
            Label(c, p.Body, $"{Math.Min(_gate + 1, race.Gates.Length)} / {race.Gates.Length}", timer, 77, 0.77f, 90, Gold);
            if (_elapsed < 0.65f)
            {
                Picture(c, "I_RA_BURST", new Rect2(256, 176, 128, 128));
                Label(c, p.Title, _countdown > 1 ? "READY" : _countdown > 0 ? "SET" : "GO!",
                    320, 201, 1.36f, 190, Gold);
            }
            string hint = p.Text(race.Storm ? 711 : Hint[(int)gate.Kind]);
            if (race.Storm) hint = hint.Replace(" BEFORE ", "\\nBEFORE ");
            if (!race.Storm && _countdown > 0) hint += "\\nBRONZE  " + Clock(race.Times[3]);
            Notice(c, p, Player.Binds.Told(hint));
            return;
        }
        if (_tracked != null && _tracked != _near) Arrow(c, p, _tracked.Icon.Position, Gold);
        if (_notice > 0)
        {
            int n = _counts[_category], total = _totals[_category];
            Notice(c, p, n == total ? p.Text(Complete[_category]) :
                Format(p.Text(Picked[_category]), "%d", n.ToString(), total.ToString()), true);
        }
        else if (_near != null && At(_near) is { } start)
        {
            string title = start.Storm ? $"JOHNNY STORM\\nPRESS ~square TO START THE RACE!" :
                Format(p.Text(686), "%s", p.Text(695-start.Tier),
                    p.Text(691-start.Medal(_best.GetValueOrDefault(start.Id))));
            Notice(c, p, Player.Binds.Told(title));
        }
    }

    private void Arrow(Control c, MenuPanel p, Vector3 target, Color color)
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null) return;
        Vector3 local = camera.ToLocal(target);
        Vector2 half = GetViewport().GetVisibleRect().Size / 2;
        Vector2 offset = local.Z >= 0 ? new Vector2(local.X >= 0 ? 1 : -1, 0) * half.X :
            camera.UnprojectPosition(target) - half;
        offset *= 240 / Math.Min(half.X, half.Y);
        float edge = Math.Max(Math.Abs(offset.X)/277, Math.Abs(offset.Y)/156);
        Vector2 pos = new Vector2(320, 240) + offset / Math.Max(1, edge);
        Vector2 dir = edge > 1 ? offset.Normalized() : Vector2.Down;
        if (edge <= 1) pos.Y -= 34;
        Vector2 side = dir.Orthogonal();
        void Pointer(float size, Color tint) => c.DrawColoredPolygon(
            [pos+dir*size, pos+(side*0.8f-dir)*size, pos-dir*size*0.5f, pos-(side*0.8f+dir)*size], tint);
        Pointer(13, Ink);
        Pointer(10, color);
        Label(c, p.Body, $"{Math.Round(Center.DistanceTo(target))} M", pos.X, pos.Y-28, 0.75f, 75, Paper);
    }

    private void DrawResult(Control c, MenuPanel p, Course race)
    {
        bool won = _grade > 0;
        Box(c, new Rect2(158, 140, 324, 180), won ? "i_gradient_completed" : "i_gradient_failed");
        Label(c, p.Title, won && _champion is { } mate && _shared is { Partner.Shown: true } both ? both.Champion(mate) : p.Text(won ? 675 : 674), 320, 140, 0.83f, 271, Paper);
        if (!race.Storm && won)
        {
            Picture(c, "i_medal_" + MedalImages[_grade], new Rect2(362, 177, 93, 93));
            Label(c, p.Title, p.Text(414 + _grade).Replace("\\n", " "), 260, 181, 0.84f, 180, Gold);
            Label(c, p.Body, p.Text(676).Replace("%z", Clock(_elapsed)), 260, 216, 0.8f, 176, Paper);
            Label(c, p.Body, _newBest ? "NEW BEST TIME!" : "BEST  " + Clock(_best[race.Id]),
                260, 238, 0.79f, 176, Gold);
            if (TierWins(race.Tier) == 5 && _wins == race.Tier+1) Notice(c, p, p.Text(710), true);
        }
        else
        {
            string line = !won ? (race.Storm ? "JOHNNY STORM WON!" : p.Text(673)) :
                p.Text(race.Id == 4 ? 712 : 706+race.Id);
            Label(c, p.Body, line, 320, 190, 0.95f, 300, Gold);
            if (won && race.Id < 3)
                Label(c, p.Body, p.Text(770+race.Id).Replace("\\n", " "), 320, 222, 0.84f, 294, Paper);
            else Label(c, p.Body, Clock(_elapsed), 320, 222, 0.86f, 288, Paper);
        }
        Label(c, p.Body, p.Text(503), 320, 267, 0.81f, 302, Paper);
        Label(c, p.Body, Player.Binds.Hint("Q / X   YES             E / Y   NO"), 320, 291, 0.86f, 295, Gold);
    }

    private static readonly string[] Places = ["ESU", "THESPOT", "ESAM", "BAXTERBLDG", "LATVERIAN",
        "DAILYBUGLE", "DOCSTRANGE", "MIDTWNHIGH", "PARKRHOUSE", "QUENBRIDGE", "REEDRICH",
        "PARKCASTLE", "TRASKTOWER", "EASTTUNELL", "STULIBERTY"];
    private readonly List<(string Title, string Texture)> _gallery = [];
    private TokenSite[] _events = [];
    private int _page;
    private bool _browseRaces;
    private Texture2D? _image;

    internal void OpenCollection()
    {
        _gallery.Clear();
        foreach (var s in _sites)
        {
            if (!_found.Contains(s.Id) || s.Label.Length < 2 || !int.TryParse(s.Label[^2..], out int n)) continue;
            if (s.Type == 0 && n is >= 1 and <= 15) _gallery.Add(($"LANDMARK  {n:00}", "U_I_FULL_" + Places[n-1]));
            if (s.Type != 1) continue;
            foreach (string v in n switch { 1 => new[] {"A","B","C"}, 2 or 54 => ["A","B"], _ => [""] })
                _gallery.Add(($"COVER  {n:00}{v}", $"U_COV_{n:00}{v}_COV"));
        }
        _events = _sites.Where(s => _playing && s.Type is 4 or 8 && s.Icon.Visible)
            .OrderBy(s => s.Type == 8 ? 0 : _best.ContainsKey(s.Course) ? 2 : 1)
            .ThenBy(s => s.Icon.Position.DistanceSquaredTo(Center)).ToArray();
        _browseRaces = _gallery.Count == 0;
        _page = 0;
        Browse(0);
    }

    internal void SwitchPage()
    {
        _page = 0;
        _browseRaces = !_browseRaces;
        Browse(0);
    }

    internal void Browse(int step)
    {
        int count = _browseRaces ? _events.Length : _gallery.Count;
        _page = count == 0 ? 0 : Mathf.PosMod(_page + step, count);
        _image = _browseRaces || count == 0 ? null : _assets.ResolveTexture(_source, _gallery[_page].Texture);
    }

    internal bool Track()
    {
        if (!_playing || !_browseRaces || _events.Length == 0) return false;
        _tracked = _tracked == _events[_page] ? null : _events[_page];
        return true;
    }

    internal void DrawCollection(Control c, MenuPanel p)
    {
        Box(c, new Rect2(29, 33, 582, 406), "i_gradient_text");
        Label(c, p.Title, "TOKENS", 49, 50, 1.28f, 180, Paper, false);
        string[] labels = ["LANDMARKS", "COVERS", "SECRETS"];
        for (int i = 0; i < 3; i++)
        {
            Label(c, p.Body, labels[i], 50, 120+i*33, 0.87f, 115, Paper, false);
            Label(c, p.Body, $"{_counts[i]} / {_totals[i]}", 198, 120+i*33, 0.87f, 70, Gold);
        }
        Label(c, p.Body, $"RACES    {Medals} / {RaceCount}", 50, 236, 0.9f, 175, Paper, false);
        Label(c, p.Body, $"STORM    {_wins} / 5", 50, 266, 0.9f, 175, Paper, false);
        Label(c, p.Body, $"SWING SPEED    {Math.Min(4, _wins+1)} / 4", 50, 296, 0.9f, 175, Gold, false);
        if (_wins is > 0 and < 5 && !CanChallenge)
            Label(c, p.Body, $"{5-TierWins(_wins-1)} MORE {p.Text(696-_wins).TrimEnd('!')} MEDALS", 50, 330, 0.74f, 176, Paper, false);

        c.DrawRect(new Rect2(249, 55, 340, 324), new Color(Colors.Black, 0.58f));
        if (_browseRaces && _events.Length > 0 && At(_events[_page]) is { } race)
        {
            TokenSite site = _events[_page];
            Label(c, p.Title, race.Storm ? "JOHNNY STORM" : $"RACE {race.Id+1:00}   {p.Text(695-race.Tier)}",
                419, 84, 1, 310, Gold);
            Label(c, p.Body, $"{Math.Round(site.Icon.Position.DistanceTo(Center))} M", 419, 125, 1, 210, Paper);
            string times = race.Storm ? p.Text(711).Replace(" BEFORE ", "\\nBEFORE ") : Format(p.Text(702), "%z", Clock(_best.GetValueOrDefault(race.Id)),
                Clock(race.Times[0]), Clock(race.Times[1]), Clock(race.Times[2]), Clock(race.Times[3]));
            int row = 0;
            foreach (string line in times.Split("\\n"))
                Label(c, p.Body, line, 419, 163+row++*24, 0.9f, 305, Paper);
            Label(c, p.Body, Player.Binds.Hint(site == _tracked ? "ENTER   STOP TRACKING" : "ENTER   TRACK RACE"), 419, 307, 0.9f, 300, Gold);
            Label(c, p.Body, $"<   {_page+1} / {_events.Length}   >", 419, 346, 0.81f, 300, Paper);
        }
        else if (!_browseRaces && _gallery.Count != 0)
        {
            if (_image != null && _gallery[_page].Texture.StartsWith("U_COV_"))
            {
                float zoom = Math.Min(c.Size.X / 640, c.Size.Y / 480);
                Vector2 origin = (c.Size - new Vector2(640, 480) * zoom) / 2;
                c.DrawSetTransform(origin + new Vector2(419, 198) * zoom, Mathf.Pi / 2, Vector2.One * zoom);
                c.DrawTextureRectRegion(_image, new Rect2(-130, -84, 260, 168), new Rect2(0, 0, 396, 256));
                c.DrawSetTransform(origin, 0, Vector2.One * zoom);
            }
            else if (_image != null)
            {
                Vector2 size = _image.GetSize();
                size *= Math.Min(320/size.X, 260/size.Y);
                c.DrawTextureRect(_image, new Rect2(new Vector2(419, 198)-size/2, size), false);
            }
            Label(c, p.Body, $"{_gallery[_page].Title}      {_page+1} / {_gallery.Count}", 419, 346, 0.88f, 300, Gold);
        }
        else Label(c, p.Body, _browseRaces ? "NO AVAILABLE RACES" : "FIND A LANDMARK OR COVER TOKEN",
            419, 205, 0.85f, 310, Paper);
        Label(c, p.Body, Player.Binds.Hint("UP / DOWN   ART OR RACES      LEFT / RIGHT   BROWSE      ESC   BACK"), 320, 402, 0.77f, 548, Paper);
    }
}
