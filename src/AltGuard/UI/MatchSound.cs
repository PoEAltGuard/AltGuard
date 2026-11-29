using System.Globalization;
using System.Media;
using AltGuard.Core.Audio;
using AltGuard.Native;

namespace AltGuard.UI;

/// <summary>
/// Plays the match sound on the UI thread: a synthesized two-tone chime (16-bit PCM WAV built in memory, cached per volume,
/// played with SoundPlayer) or a user file played through winmm MCI. It only plays audio; it never touches the game.
/// </summary>
internal sealed class MatchSound : IDisposable
{
    private const string MciAlias = "altguard_match";

    private readonly Dictionary<int, SoundPlayer> _cache = new();
    private readonly Action<string> _log;
    private bool _loggedFallback;
    private bool _mciOpen;

    public MatchSound(Action<string> log) => _log = log;

    /// <summary>Plays the chime, or <paramref name="file"/> when it is non-empty and playable (falls back to the chime and logs once).</summary>
    public void Play(string file, int volume)
    {
        volume = Math.Clamp(volume, 0, 100);
        if (volume == 0) return;
        if (!string.IsNullOrWhiteSpace(file))
        {
            if (TryPlayFile(file.Trim(), volume)) return;
            if (!_loggedFallback)
            {
                _loggedFallback = true;
                _log("match sound file could not be played (" + file + "); using the built-in chime");
            }
        }
        PlayBuiltIn(volume);
    }

    private void PlayBuiltIn(int volume)
    {
        try
        {
            if (!_cache.TryGetValue(volume, out var player))
            {
                player = new SoundPlayer(new MemoryStream(ChimeSynth.Build(volume)));
                player.Load();
                _cache[volume] = player;
            }
            player.Play(); // asynchronous: returns at once
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or TimeoutException or UnauthorizedAccessException)
        {
            // Sound is optional.
        }
    }

    private bool TryPlayFile(string file, int volume)
    {
        try
        {
            if (!File.Exists(file)) return false;
            CloseMci();
            string q = "\"" + file + "\"";
            if (NativeMethods.mciSendString("open " + q + " type mpegvideo alias " + MciAlias, null, 0, IntPtr.Zero) != 0) return false;
            _mciOpen = true;
            // Volume is on a 0-1000 scale; a failure here (some devices) is not fatal.
            NativeMethods.mciSendString("setaudio " + MciAlias + " volume to " + (volume * 10).ToString(CultureInfo.InvariantCulture), null, 0, IntPtr.Zero);
            if (NativeMethods.mciSendString("play " + MciAlias + " from 0", null, 0, IntPtr.Zero) != 0)
            {
                CloseMci();
                return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private void CloseMci()
    {
        if (!_mciOpen) return;
        _mciOpen = false;
        try { NativeMethods.mciSendString("close " + MciAlias, null, 0, IntPtr.Zero); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { /* nothing to close */ }
    }

    public void Dispose()
    {
        CloseMci();
        foreach (var p in _cache.Values) p.Dispose();
        _cache.Clear();
    }
}
