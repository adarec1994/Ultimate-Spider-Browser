using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Models;

public partial class CityWorld
{
    private const float Recovers = 5f, Along = 25f;
    internal Outbox? Out { get; private set; }
    private bool _sharing;
    private readonly HashSet<int> _ready = [];
    private readonly Dictionary<int, int> _beats = [];
    private const int Reminds = 60;
    private const float Every = 4f;
    private (byte Swing, float Combat)? _might;
    private readonly Dictionary<int, (byte Swing, float Combat)> _toldMight = [];
    public float CombatLevel => Visiting && _might is { } might ? might.Combat : Story?.Var("gv_combat_level") ?? Every;
    public int SwingSpeed => _hero?.Swing.SpeedLevel ?? 0;
    internal bool WantsTale { get; private set; }

    private Story.Story? Echoing()
    {
        if (Echo != null || _cityAssets == null && _runtime == null) return Echo;
        try { Echo = SpiderBrowser.Story.Story.Echo(this, _runtime!); }
        catch (Exception e)
        {
            GD.PushWarning($"[Online] The host's story cannot be shown: {e.Message}");
            return null;
        }
        if (Echo == null) return null;
        AddChild(Echo);
        _layers.Add(Echo);
        return Echo;
    }

    internal void Order(string input, int site) => Out?.Add(News.Command, to =>
    {
        to.Write(input);
        to.Write((short)site);
    });

    internal void Press(byte what) => Out?.Add(News.Press, to => to.Write(what));

    internal void Wound(int id, float lost) => Out?.Add(News.Reach, to =>
    {
        to.Write((ushort)id);
        to.Small(lost);
    });

    internal void Show(float when, float dt)
    {
        Life?.Show(when, dt);
        Echo?.Show(when);
    }

    internal void Share(bool on)
    {
        if (on == _sharing) return;
        _sharing = on;
        Out = on ? new Outbox() : null;
        if (_damage != null) _damage.Broke = on ? (foot, name) => Out?.Add(News.Break, to =>
        {
            to.Point(foot);
            to.Write(name);
        }) : null;
        Life?.Mirror(on && Visiting);
        Life?.Introduce();
        Story?.Introduce();
        Tokens?.Share(on ? this : null);
        _beats.Clear();
        _toldMight.Clear();
        if (!on && Echo is { } echo)
        {
            echo.EndEcho();
            _layers.Remove(echo);
            echo.QueueFree();
            Echo = null;
        }
        _ready.Clear();
        _might = null;
        if (!on || !Visiting) return;
        Out!.Open(0);
        Out.Add(News.Ready);
    }

    internal void Invite(int number)
    {
        if (!Visiting) Out?.Open(number);
    }

    internal void Dismiss(int number)
    {
        Farewell(number);
        _refused.Remove(number);
        _ready.Remove(number);
        _beats.Remove(number);
        Out?.Close(number);
        Life?.Introduce(number);
        Story?.Introduce(number);
        Tokens?.Introduce(number);
    }

    internal void Depict(int number, Frames frames, float clock)
    {
        if (Visiting || Out == null || AllyOf(number) is not { } ally) return;
        int beat = _beats[number] = _beats.GetValueOrDefault(number) + 1;
        if (!_ready.Contains(number))
        {
            if (beat % Reminds == 0) Out.AddTo(number, News.Ready);
            return;
        }
        Out.Only = number;
        try { Depict(ally, frames, clock, beat); }
        finally { Out.Only = null; }
    }

    private void Depict(Ally ally, Frames frames, float clock, int beat)
    {
        (byte Swing, float Combat) might = ((byte)SwingSpeed, CombatLevel);
        if (!_toldMight.TryGetValue(ally.Number, out var told) || told != might)
        {
            _toldMight[ally.Number] = might;
            Out?.Add(News.Might, to =>
            {
                to.Write(might.Swing);
                to.Write(might.Combat);
            });
        }
        Life?.Depict(frames, clock, ally);
        if (beat % 2 == 0) Story?.Depict(frames, ally);
        else if (Out is { } news) Tokens?.Depict(frames, news, ally.Number);
    }

    internal void Learn(int who, News news, byte[] body)
    {
        using var from = new BinaryReader(new MemoryStream(body));
        if (news == News.Break)
        {
            var foot = from.Point();
            string name = from.ReadString();
            _damage?.Fell(foot, name);
            if (!Visiting) Out?.AddBut(who, News.Break, to =>
            {
                to.Point(foot);
                to.Write(name);
            });
        }
        else if (Visiting)
            switch (news)
            {
                case News.Ready: Out?.Add(News.Ready); break;
                case News.Look:
                    string district = from.ReadString();
                    SetLook(district, from.ReadByte());
                    break;
                case News.Might:
                    byte swing = from.ReadByte();
                    float combat = from.ReadSingle();
                    if (!float.IsFinite(combat)) break;
                    _might = (swing, combat);
                    SwingLevel = swing;
                    break;
                case News.Aid: Aids(from); break;
                case News.Duel: Tokens?.LearnDuel(from); break;
                case News.Crown: Crown(from.ReadUInt16()); break;
                case News.Bring: Follow(from.Point()); break;
                case News.Sites or News.Race: Tokens?.Learn(news, from); break;
                case >= News.Stage and <= News.Hush:
                    if (!StoryMode) WantsTale = true;
                    Echoing()?.Learn(news, from);
                    break;
                default: Life?.Learn(news, from); break;
            }
        else
            switch (news)
            {
                case News.Ready:
                    _ready.Add(who);
                    _toldMight.Remove(who);
                    Life?.Introduce(who);
                    Story?.Introduce(who);
                    Tokens?.Introduce(who);
                    foreach (var (place, variant) in _shown)
                        Out?.AddTo(who, News.Look, to =>
                        {
                            to.Write(place);
                            to.Write((byte)variant);
                        });
                    break;
                case News.Press:
                    byte what = from.ReadByte();
                    if (Story != null) Story.Pushed(what);
                    else if (what == 100 && AllyOf(who)?.Body is { } mate) Tokens?.WallJump(mate.GlobalPosition + mate.RootOffset);
                    break;
                case News.Aid: Aids(from); break;
                case News.Gate: Reported(who, from); break;
                case News.Command:
                    string input = from.ReadString();
                    Tokens?.Ordered(input, from.ReadInt16());
                    break;
                case News.Reach:
                    int id = from.ReadUInt16();
                    Story?.Wounded(id, from.Small());
                    break;
                default: Life?.Obey(who, news, from); break;
            }
    }

    internal void Urgent(News news, byte[] body)
    {
        using var from = new BinaryReader(new MemoryStream(body));
        if (news != News.Smite || !Visiting || ActiveHero is not { } hero) return;
        var blow = from.Blow(_ => null);
        hero.Suffer(blow, from.Way());
    }

    private void Follow(Vector3 place)
    {
        if (_hero is not { } hero) return;
        if (hero.Down) hero.Health.Refill(hero.Health.Most);
        Vector3[] spots = [new(1.2f, 0.4f, 0.8f), new(-1.2f, 0.4f, 0.8f), new(1.2f, 0.4f, -0.8f), new(-1.2f, 0.4f, -0.8f)];
        var spot = Array.Find(spots, s => hero.Ray(place, place + s * 1.5f) == null && hero.Ray(place + s, place + s + Vector3.Down * 4f) != null);
        Teleport(place + spot, spot != default);
    }
}
