using Godot;
using SpiderBrowser.Frontend;
using SpiderBrowser.Models;
using SpiderBrowser.Online;
using SpiderBrowser.Player;
using SpiderBrowser.Scenes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SpiderBrowser.Story;

internal sealed class StoryMate(Func<SpiderMan?> body) : StoryEntity
{
    public SpiderMan? Mate => body() is { } found && GodotObject.IsInstanceValid(found) ? found : null;
    public override Node3D? Body => Mate;
    public override Vector3 Place
    {
        get => Mate is { } mate ? GameSpace.ToGodot(mate.GlobalPosition + Vector3.Up * mate.RootOffset.Y) : new Vector3(0f, -10000f, 0f);
        set { }
    }

    public override void Destroy() { }
}

public partial class Story
{
    private const byte Thing = 20, Meters = 21;
    internal const ushort TheHero = 0xFFFF, Nobody = 0;
    private const int Refresh = 20;

    private sealed class Echoing
    {
        public int Id, Sent = int.MinValue;
        public bool Named;
        public (Transform3D Pose, bool Visible, Vector3 Tint, float Alpha)? Last, First;
    }

    private readonly Dictionary<StoryEntity, Echoing> _told = [];
    private readonly Dictionary<StorySound, (int Id, double Since)> _heardOf = [];
    private StoryMate _mate = null!;
    private byte[] _toldStage = [], _toldBoard = [];
    private SceneStage? _toldScene;
    private StoryFilm? _toldFilm;
    private string _filmName = "";
    private int _shares, _ids;

    private int IdOf(StoryEntity? entity) => entity switch
    {
        null => Nobody,
        StoryHero => TheHero,
        StoryMember { Whole: var whole } => IdOf(whole),
        _ => _told.GetValueOrDefault(entity)?.Id ?? Nobody
    };

    private int _turns;
    private bool Lends => (_turns & 1) == 1 && !Echoes && !Racing && _mate is { Valid: true };

    private float Reach(Vector3 left, Vector3 right)
    {
        float apart = left.DistanceTo(right);
        if (Echoes || Racing || _mate is not { Valid: true }) return apart;
        Vector3 hero = _hero.Place, mate = _mate.Place;
        if (Same(left)) return MathF.Min(apart, Swapped(left).DistanceTo(right));
        return Same(right) ? MathF.Min(apart, Swapped(right).DistanceTo(left)) : apart;

        bool Same(Vector3 point) => MathF.Abs(point.X - hero.X) < 0.001f && MathF.Abs(point.Z - hero.Z) < 0.001f;
        Vector3 Swapped(Vector3 point) => new(mate.X, point.Y + (MathF.Abs(point.Y - hero.Y) < 0.001f ? mate.Y - hero.Y : 0f), mate.Z);
    }

    internal void Introduce()
    {
        _told.Clear();
        _heardOf.Clear();
        (_toldStage, _toldBoard, _toldScene, _toldFilm) = ([], [], null, null);
        if (_duel != null) SayDuel(_duel);
    }

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        var to = new MemoryStream();
        using var writer = new BinaryWriter(to);
        write(writer);
        return to.ToArray();
    }

    internal void Depict(Frames frames, Vector3 eye)
    {
        if (Echoes || _city.Out is not { } news) return;
        _shares++;
        byte[] stage = Bytes(to =>
        {
            string[] packs = [.. (_missions.Current is { } mission ? new[] { "PK_" + mission.Script.ToUpperInvariant() } : []).Concat(_packs)];
            to.Write((byte)Math.Min(packs.Length, 255));
            foreach (string pack in packs.Take(255)) to.Write(pack);
            to.Write(MissionName);
            to.Write(Var("g_mission_type"));
            to.Write(Var("g_mission_status"));
            to.Write(Finished);
        });
        if (!stage.AsSpan().SequenceEqual(_toldStage)) news.Add(News.Stage, to => to.Write(_toldStage = stage));
        Depict(frames, news, eye);
        if (_stage != _toldScene)
        {
            _toldScene = _stage;
            if (_stage is { Over: false } scene)
                news.Add(News.Scene, to =>
                {
                    to.Write(scene.Name);
                    to.Write((byte)Math.Min(scene.Given.Count, 255));
                    foreach (var given in scene.Given.Take(255)) to.Write((ushort)IdOf(given));
                });
            else news.Add(News.SceneOver);
        }
        var film = _film is { Over: false } ? _film : null;
        if (film != _toldFilm)
        {
            _toldFilm = film;
            news.Add(News.Film, to => to.Write(film == null ? "" : _filmName));
        }
        Depict(news);
        byte[] board = Bytes(WriteBoard);
        if (!board.AsSpan().SequenceEqual(_toldBoard)) news.Add(News.Board, to => to.Write(_toldBoard = board));
        WriteMeters(frames.Record(Meters));
        frames.Flush();
    }

    private void Depict(Frames frames, Outbox news, Vector3 eye)
    {
        foreach (var entity in _entities)
        {
            if (!entity.Valid || entity is { File: "", Spec: null }) continue;
            if (!_told.TryGetValue(entity, out var told)) _told[entity] = told = new Echoing { Id = ++_ids % 60000 + 1 };
            if (entity is StoryPerson person)
            {
                if (told.Named || !(_city.Life?.Shares(person.Person) ?? false)) continue;
                told.Named = true;
                Name(1, person.Person.Tag);
                continue;
            }
            if (entity is StoryCar car)
            {
                if (told.Named || !(_city.Life?.Shares(car.Ride) ?? false)) continue;
                told.Named = true;
                Name(2, car.Ride.Tag);
                continue;
            }
            var body = entity.Body!;
            if (!body.IsInsideTree()) continue;
            var now = (body.GlobalTransform, body.Visible, entity.Tint, entity.Alpha);
            told.First ??= now;
            if (!told.Named)
            {
                if (entity.Standing && Same(told.First.Value, now)) continue;
                if (entity is { Standing: false, Spec: null }) continue;
                told.Named = true;
                Name(entity.Standing ? (byte)3 : (byte)0, 0);
            }
            bool same = told.Last is { } last && Same(last, now);
            if (same && _shares - told.Sent < Refresh) continue;
            (told.Last, told.Sent) = (now, _shares + (same ? told.Id % 7 : 0));
            var to = frames.Record(Thing);
            to.Write((ushort)told.Id);
            new ThingGlimpse { At = now.GlobalTransform.Origin, Pose = now.GlobalTransform, Visible = now.Visible, Tint = new Color(now.Tint.X, now.Tint.Y, now.Tint.Z, now.Alpha) }.Write(to);

            void Name(byte kind, int tag) => news.Add(News.Thing, to =>
            {
                to.Write((ushort)told.Id);
                to.Write(kind);
                to.Write(entity.Name);
                to.Write(entity.Spec?.Path ?? entity.File);
                to.Write(entity.Spec?.Pack ?? "");
                to.Write((ushort)tag);
            });
        }
        foreach (var (entity, told) in _told.Where(t => !t.Key.Valid || !_entities.Contains(t.Key)).ToArray())
        {
            _told.Remove(entity);
            if (told.Named) news.Add(News.Lost, to => to.Write((ushort)told.Id));
        }
    }

    private static bool Same((Transform3D Pose, bool Visible, Vector3 Tint, float Alpha) one, (Transform3D Pose, bool Visible, Vector3 Tint, float Alpha) other) =>
        one.Visible == other.Visible && one.Tint == other.Tint && one.Alpha == other.Alpha && one.Pose.IsEqualApprox(other.Pose);

    private void Depict(Outbox news)
    {
        foreach (var sound in _sounds)
        {
            if (!sound.Wanted || sound.Over || _heardOf.ContainsKey(sound) || sound.Entity != null && sound.Entity is not StoryHero && IdOf(sound.Entity) == Nobody && sound.Entity.Valid && sound.Entity is not StoryMember && _shares % 10 != 0) continue;
            _heardOf[sound] = (++_ids, _now);
            int id = _ids;
            var place = sound.Entity?.Place ?? sound.Place;
            news.Add(News.Sound, to =>
            {
                to.Write(id);
                to.Write(sound.Name);
                to.Write(sound.Music);
                to.Small(Math.Clamp(sound.Wait, 0f, 1000f));
                to.Write((ushort)IdOf(sound.Entity));
                to.Write(place != null);
                if (place is { } at) to.Point(at);
            });
        }
        foreach (var (sound, (id, since)) in _heardOf.ToArray())
        {
            bool gone = sound.Over || !_sounds.Contains(sound);
            if (!gone && sound.Fade <= 0f) continue;
            _heardOf.Remove(sound);
            float length = sound.Clip?.Loading is { IsCompletedSuccessfully: true, Result: { } wave } ? (float)wave.GetLength() : 0f;
            if (gone && !sound.Music && length > 0f && _now - since > length - 0.4f) continue;
            news.Add(News.Hush, to =>
            {
                to.Write(id);
                to.Small(gone ? 0f : sound.Fade);
            });
        }
    }

    private void WriteBoard(BinaryWriter to)
    {
        var (hint, look) = Hud?.Hinted ?? ("", 0);
        to.Write(hint);
        to.Write((byte)look);
        var (title, text, boxLook) = Hud?.Boxed ?? ("", "", 0);
        to.Write(title);
        to.Write(text);
        to.Write((byte)boxLook);
        to.Write(Hud?.Dims == true);
        to.Write(_bare);
        to.Write((byte)Math.Clamp(_heat, 0, 255));
        to.Write((byte)_alarms.Count);
        to.Write(Credits != null);
        to.Write(_screen != null);
        _screen?.WriteBoard(to);
    }

    private void WriteMeters(BinaryWriter to)
    {
        var trackers = _trackers.Where(t => !t.Gone && t.Target.Valid).Take(20).ToArray();
        to.Write((byte)trackers.Length);
        foreach (var tracker in trackers)
        {
            to.Write((ushort)IdOf(tracker.Target));
            to.Write((byte)tracker.Icon);
            to.Write((byte)((tracker.Pointed ? 1 : 0) | (tracker.Mapped ? 2 : 0) | (tracker.HealthShown ? 4 : 0)));
            to.Point(tracker.Target.Place);
            float most = tracker.Target.Number("MAX_HIT_POINTS");
            to.Share(most > 0f ? Math.Clamp(tracker.Target.Number("HIT_POINTS") / most, 0f, 1f) : 1f);
        }
        to.Write((byte)_alarms.Count);
        foreach (var alarm in _alarms)
        {
            to.Point(alarm.Of is { Valid: true } of ? of.Place : alarm.Place);
            to.Share(alarm.Left);
        }
        to.Write(_screen != null);
        _screen?.WriteMeters(to);
    }

    internal void Wounded(int id, float lost)
    {
        if (lost > 0f && _told.FirstOrDefault(t => t.Value.Id == id).Key is StoryWard { Valid: true } thing) thing.Ward.Suffer(Math.Min(lost, 1000f));
    }

    internal void Pushed(byte what)
    {
        if (!Playing || Hud?.Asking == true || _stage is { Over: false }) return;
        if (what < SharedButtons) _machine.Raise($"script_controller::{Pad[what].Name}_PRESSED", _controller);
        else WallJumped();
    }
}

internal sealed class ThingGlimpse : Traffic.Glimpse
{
    public Transform3D Pose;
    public bool Visible;
    public Color Tint = Colors.White;

    public void Write(BinaryWriter to)
    {
        var scale = Pose.Basis.Scale;
        bool sized = !scale.IsEqualApprox(Vector3.One), tinted = Tint != Colors.White;
        to.Write((byte)((Visible ? 1 : 0) | (sized ? 2 : 0) | (tinted ? 4 : 0)));
        to.Point(Pose.Origin);
        to.Turn(Pose.Basis.Orthonormalized().GetRotationQuaternion());
        if (sized) to.Way(scale);
        if (tinted) to.Write(Tint.ToRgba32());
    }

    public static ThingGlimpse Read(BinaryReader from, float when)
    {
        byte flags = from.ReadByte();
        var seen = new ThingGlimpse { When = when, Visible = (flags & 1) != 0, At = from.Point(), Turn = from.Turn() };
        var scale = (flags & 2) != 0 ? from.Way() : Vector3.One;
        if ((flags & 4) != 0) seen.Tint = new Color(from.ReadUInt32());
        seen.Pose = new Transform3D(new Basis(seen.Turn).ScaledLocal(scale), seen.At);
        return seen;
    }
}
