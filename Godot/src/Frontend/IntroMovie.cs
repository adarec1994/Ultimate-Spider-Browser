using Godot;
using SpiderBrowser.Archive;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Environment = System.Environment;

namespace SpiderBrowser.Frontend;

internal sealed class IntroMovie : IDisposable
{
    private readonly Channel<byte[]> _frames = Channel.CreateBounded<byte[]>(4);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _decoder;
    private readonly int _width, _height, _count;
    private readonly double _fps;
    private int _presented;
    private double _seconds;
    private byte[]? _audio;
    private string? _failure;

    public ImageTexture? Picture { get; private set; }
    public bool Started => _presented > 0;

    internal static string? FindDecoder()
    {
        var configured = Environment.GetEnvironmentVariable("USM_FFMPEG");
        if (File.Exists(configured)) return Path.GetFullPath(configured);
        var exe = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var path = Path.Combine(dir.Trim('"'), exe);
            if (Path.IsPathFullyQualified(path) && File.Exists(path)) return path;
        }
        string python = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Python");
        if (!Directory.Exists(python)) return null;
        foreach (var install in Directory.EnumerateDirectories(python, "Python*").OrderDescending())
        {
            var dir = Path.Combine(install, "site-packages", "imageio_ffmpeg", "binaries");
            if (!Directory.Exists(dir)) continue;
            var path = Directory.EnumerateFiles(dir, "ffmpeg-*.exe").FirstOrDefault();
            if (path != null) return path;
        }
        return null;
    }

    internal IntroMovie(string decoder, GameEntry file, bool embeddedSound, float most = 15f)
    {
        var header = file.ReadPrefix(44);
        if (header.Length < 44 || !header.AsSpan().StartsWith("BIK"u8)) throw new InvalidDataException(file.Name);
        int Read(int offset) => BitConverter.ToInt32(header, offset);
        _width = Read(20);
        _height = Read(24);
        _count = Read(8);
        _fps = Read(28) / (double)Read(32);
        if (_width is <= 0 or > 1920 || _height is <= 0 or > 1080 || _count <= 0 ||
            !double.IsFinite(_fps) || _fps is < 1 or > 120) throw new InvalidDataException(file.Name);
        _decoder = Task.Run(() => Decode(decoder, file.Source, embeddedSound && Read(40) > 0, most, _stop.Token));
    }

    private static Process Open(string exe, string file, bool sound, float most = 0f)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in new[] { "-nostdin", "-v", "error", "-f", "bink", "-i", file })
            info.ArgumentList.Add(arg);
        string[] output = sound
            ? ["-vn", .. most > 0f ? new[] { "-t", $"{(int)most}" } : [], "-ac", "2", "-ar", "44100", "-f", "s16le", "pipe:1"]
            : ["-an", "-fps_mode", "passthrough", "-pix_fmt", "rgb24", "-f", "rawvideo", "pipe:1"];
        foreach (var arg in output) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new IOException("Cannot start the Bink decoder.");
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
    }

    private async Task Decode(string exe, string file, bool sound, float most, CancellationToken stop)
    {
        try
        {
            stop.ThrowIfCancellationRequested();
            if (sound)
            {
                using var audio = Open(exe, file, true, most);
                using var cancel = stop.Register(() => Stop(audio));
                var errors = audio.StandardError.ReadToEndAsync();
                using var buffer = new MemoryStream();
                await audio.StandardOutput.BaseStream.CopyToAsync(buffer, stop);
                await audio.WaitForExitAsync(stop);
                if (audio.ExitCode == 0) _audio = buffer.ToArray();
                else _failure = await errors;
            }
            stop.ThrowIfCancellationRequested();
            using var video = Open(exe, file, false);
            using var registration = stop.Register(() => Stop(video));
            var stderr = video.StandardError.ReadToEndAsync();
            try
            {
                for (int i = 0; i < _count; ++i)
                {
                    var frame = new byte[_width * _height * 3];
                    await video.StandardOutput.BaseStream.ReadExactlyAsync(frame, stop);
                    await _frames.Writer.WriteAsync(frame, stop);
                }
            }
            catch (EndOfStreamException)
            {
                _failure = "Bink stream ended early. " + await stderr;
            }
            finally { Stop(video); }
        }
        catch (Exception e) { if (!stop.IsCancellationRequested) _failure = e.Message; }
        finally { _frames.Writer.TryComplete(); }
    }

    public bool Update(double delta, AudioStreamPlayer player)
    {
        if (Started) _seconds += delta;
        var due = (int)(_seconds * _fps);
        byte[]? newest = null;
        while (_presented <= due && _frames.Reader.TryRead(out var frame))
        {
            newest = frame;
            ++_presented;
        }
        if (newest != null)
        {
            using var image = Image.CreateFromData(_width, _height, false, Image.Format.Rgb8, newest);
            if (Picture == null)
            {
                Picture = ImageTexture.CreateFromImage(image);
                if (_audio is { Length: > 0 }) player.Stream = MenuAudio.Wave(_audio, 44100);
                if (player.Stream != null) player.Play();
            }
            else Picture.Update(image);
        }
        if (due < _presented || !_frames.Reader.Completion.IsCompleted) return true;
        if (_failure != null) GD.PushWarning("[Intro] " + _failure);
        return false;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _ = _decoder.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
        Picture?.Dispose();
    }
}
