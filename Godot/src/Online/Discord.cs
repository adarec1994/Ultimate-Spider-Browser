using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace SpiderBrowser.Online;

internal sealed record Activity(string First, string Second, string Picture, string PictureText, string Badge, string BadgeText, long Since = 0, Gathering? With = null);

internal sealed record Gathering(string Name, int Players, int Most, string Join);

internal sealed class Discord : IDisposable
{
    private const int Version = 1, Pipes = 10, HeadSize = 8, LongestMessage = 1 << 16, LongestText = 128, ShortestText = 2;
    private const int OpenToFriends = 1;
    private const string Joined = "ACTIVITY_JOIN";
    private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(15), Rest = TimeSpan.FromSeconds(4);

    private enum Kind { Handshake, Frame, Close, Ping, Pong }

    private readonly string _application;
    private readonly CancellationTokenSource _quit = new();
    private readonly SemaphoreSlim _changed = new(0, 1), _writing = new(1);
    private volatile Activity? _shown;
    private volatile string? _trouble;
    private readonly ConcurrentQueue<string> _joins = new();

    public string? Trouble => _trouble;

    public string? NextJoin() => _joins.TryDequeue(out string? join) ? join : null;

    public Discord(string application)
    {
        _application = application;
        Task.Run(Run);
    }

    public void Show(Activity activity)
    {
        if (activity == _shown) return;
        _shown = activity;
        if (_changed.CurrentCount == 0) _changed.Release();
    }

    public void Dispose() => _quit.Cancel();

    private async Task Run()
    {
        try
        {
            while (true)
            {
                try
                {
                    using var pipe = await Open();
                    if (pipe != null) await Talk(pipe);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
                await Task.Delay(LookAgain, _quit.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task<NamedPipeClientStream?> Open()
    {
        for (int i = 0; i < Pipes; i++)
        {
            var pipe = new NamedPipeClientStream(".", PipeName(i), PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(0, _quit.Token);
                return pipe;
            }
            catch (Exception e)
            {
                pipe.Dispose();
                if (e is not (TimeoutException or IOException or UnauthorizedAccessException)) throw;
            }
        }
        return null;
    }

    private static string PipeName(int index)
    {
        string name = $"discord-ipc-{index}";
        if (OperatingSystem.IsWindows()) return name;
        return Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Environment.GetEnvironmentVariable("TMPDIR") ?? "/tmp", name);
    }

    private async Task Talk(Stream pipe)
    {
        using var over = CancellationTokenSource.CreateLinkedTokenSource(_quit.Token);
        try
        {
            await Send(pipe, Kind.Handshake, new JsonObject { ["v"] = Version, ["client_id"] = _application }, over.Token);
            if (!await Hear(pipe, over.Token)) return;
            await Send(pipe, Kind.Frame, new JsonObject { ["cmd"] = "SUBSCRIBE", ["evt"] = Joined, ["nonce"] = Guid.NewGuid().ToString() }, over.Token);
            var hearing = Listen(pipe, over.Token);
            Activity? told = null;
            while (!hearing.IsCompleted)
            {
                if (_shown is { } now && now != told)
                {
                    await Send(pipe, Kind.Frame, Say(told = now), over.Token);
                    await Task.WhenAny(hearing, Task.Delay(Rest, over.Token));
                }
                else await Task.WhenAny(hearing, _changed.WaitAsync(over.Token));
                _quit.Token.ThrowIfCancellationRequested();
            }
            await hearing;
        }
        finally { over.Cancel(); }
    }

    private async Task Listen(Stream pipe, CancellationToken over)
    {
        while (await Hear(pipe, over)) { }
    }

    private async Task<bool> Hear(Stream pipe, CancellationToken over)
    {
        var head = new byte[HeadSize];
        await pipe.ReadExactlyAsync(head, over);
        int length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (length is < 0 or > LongestMessage) return false;
        var body = new byte[length];
        await pipe.ReadExactlyAsync(body, over);
        switch ((Kind)BinaryPrimitives.ReadInt32LittleEndian(head))
        {
            case Kind.Ping: await Send(pipe, Kind.Pong, body, over); return true;
            case Kind.Pong: return true;
            case Kind.Frame:
                if (JsonNode.Parse(body) is not JsonObject answer) return true;
                if (answer["evt"]?.ToString() == "ERROR") _trouble = answer["data"]?["message"]?.ToString();
                else if (answer["cmd"]?.ToString() == "DISPATCH" && answer["evt"]?.ToString() == Joined && answer["data"]?["secret"]?.ToString() is { } join) _joins.Enqueue(join);
                return true;
            case Kind.Close:
                _trouble = JsonNode.Parse(body)?["message"]?.ToString();
                return false;
            default: return false;
        }
    }

    private Task Send(Stream pipe, Kind kind, JsonObject message, CancellationToken over) => Send(pipe, kind, Encoding.UTF8.GetBytes(message.ToJsonString()), over);

    private async Task Send(Stream pipe, Kind kind, byte[] body, CancellationToken over)
    {
        var packet = new byte[HeadSize + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(packet, (int)kind);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), body.Length);
        body.CopyTo(packet, HeadSize);
        await _writing.WaitAsync(over);
        try { await pipe.WriteAsync(packet, over); }
        finally { _writing.Release(); }
    }

    private static JsonObject Say(Activity now)
    {
        var (activity, pictures) = (new JsonObject(), new JsonObject());
        Put(activity, "details", now.First);
        Put(activity, "state", now.Second);
        Put(pictures, "large_image", now.Picture);
        Put(pictures, "large_text", now.PictureText);
        Put(pictures, "small_image", now.Badge);
        Put(pictures, "small_text", now.BadgeText);
        if (pictures.Count != 0) activity["assets"] = pictures;
        if (now.Since > 0) activity["timestamps"] = new JsonObject { ["start"] = now.Since };
        if (now.With is { } with)
        {
            activity["party"] = new JsonObject { ["id"] = with.Name, ["size"] = new JsonArray(with.Players, with.Most), ["privacy"] = OpenToFriends };
            if (with.Join.Length != 0) activity["secrets"] = new JsonObject { ["join"] = with.Join };
        }
        return new JsonObject
        {
            ["cmd"] = "SET_ACTIVITY", ["nonce"] = Guid.NewGuid().ToString(), ["args"] = new JsonObject { ["pid"] = Environment.ProcessId, ["activity"] = activity },
        };
    }

    private static void Put(JsonObject to, string name, string text)
    {
        if (text.Length == 0) return;
        if (text.Length > LongestText) text = text[..(char.IsHighSurrogate(text[LongestText - 1]) ? LongestText - 1 : LongestText)];
        to[name] = text.PadRight(ShortestText, '\u200b');
    }
}
