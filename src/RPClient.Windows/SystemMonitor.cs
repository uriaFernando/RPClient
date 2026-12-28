using System.Runtime.InteropServices;
using RPClient.Core.Live;

namespace RPClient.Windows;

/// <summary>Lee del equipo los datos en vivo. Se usa siempre desde el mismo hilo.</summary>
public sealed partial class SystemMonitor(TimeProvider? time = null) : ILiveSource
{
    private static readonly TimeSpan ProgramsInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SongInterval = TimeSpan.FromSeconds(1);
    // Entre una canción y la siguiente hay un instante sin música; sin este margen, la presencia parpadearía.
    private static readonly TimeSpan SongGap = TimeSpan.FromSeconds(4);
    // Estos valores cambian sin parar; leerlos más a menudo agotaría los envíos que admite Discord.
    private static readonly TimeSpan UsageInterval = TimeSpan.FromSeconds(15);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly PlayerDetector _players = new();
    private Task<Song?> _reading = Task.FromResult<Song?>(null);
    private long? _songAt, _programsAt, _usageAt;
    private long _songSeenAt;
    private Song? _song;
    private ProgramRef? _app;
    private IReadOnlySet<string> _programs = new HashSet<string>();
    private (ulong Idle, ulong Total) _processor;
    private int? _cpu, _memory;

    public IReadOnlyCollection<string> Hidden
    {
        get;
        // Lo que se acaba de ocultar no debe verse ni un momento más.
        set => (field, _song, _reading) = (value, null, Task.FromResult<Song?>(null));
    } = [];

    public MusicPlayer? WebPlayer { get; set; }

    public VideoFilter Videos
    {
        get;
        set => (field, _song, _reading) = (value, null, Task.FromResult<Song?>(null));
    }

    public LiveData Read(LiveNeeds needs)
    {
        if (needs.HasFlag(LiveNeeds.Programs) && IsDue(ref _programsAt, ProgramsInterval)) _programs = Programs.GetOpen();
        if (needs.HasFlag(LiveNeeds.Usage) && IsDue(ref _usageAt, UsageInterval)) ReadUsage();
        if (needs.HasFlag(LiveNeeds.Song)) ReadSong(needs.HasFlag(LiveNeeds.Player));
        // Si está delante RPClient, se conserva el anterior: así se ve cómo quedará al volver a él.
        if (needs.HasFlag(LiveNeeds.App)) _app = Programs.GetForeground() ?? _app;

        return new(_time.GetLocalNow())
        {
            App = needs.HasFlag(LiveNeeds.App) && _app is { } app && !IsHidden(app.Process) ? app.Name : null,
            Song = needs.HasFlag(LiveNeeds.Song) ? _song : null,
            Cpu = needs.HasFlag(LiveNeeds.Usage) ? _cpu : null,
            Memory = needs.HasFlag(LiveNeeds.Usage) ? _memory : null,
            Idle = GetIdle(),
            Programs = _programs,
        };
    }

    private bool IsHidden(string process) => Hidden.Contains(process, StringComparer.OrdinalIgnoreCase);

    /// <summary>El identificador de un reproductor puede ser «Spotify.exe» o «SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify».</summary>
    private static bool Matches(string appId, string process) => appId.Contains(process, StringComparison.OrdinalIgnoreCase);

    /// <summary>La consulta no bloquea: se recoge lo que ya haya llegado y se pide lo siguiente.</summary>
    private void ReadSong(bool findPlayer)
    {
        if (!_reading.IsCompleted) return;
        // Tras un rato sin consultar, lo último que se leyó ya no vale.
        var isRecent = _songAt is { } at && _time.GetElapsedTime(at) < 5 * SongInterval;
        if (isRecent && _reading.IsCompletedSuccessfully && _reading.Result is { } song) (_song, _songSeenAt) = (song, _time.GetTimestamp());
        else if (!isRecent || _time.GetElapsedTime(_songSeenAt) > SongGap) _song = null;
        if (!IsDue(ref _songAt, SongInterval)) return;
        var (previous, hidden, web, videos) = (_song, Hidden, WebPlayer, Videos);
        _reading = Task.Run(() => MusicReader.Read(previous, id => hidden.Any(process => Matches(id, process)),
            (id, title, artist) => findPlayer || videos != VideoFilter.All ? _players.Detect(id, title, artist, Programs.GetWindowTitles, web) : default, videos));
    }

    private void ReadUsage()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref memory) != 0) _memory = (int)memory.Load;

        if (GetSystemTimes(out var idle, out var kernel, out var user) == 0) return;
        // El tiempo del núcleo ya incluye el de inactividad.
        var (before, now) = (_processor, (Idle: idle, Total: kernel + user));
        _processor = now;
        // La primera lectura solo sirve de referencia para la siguiente, que se adelanta.
        if (before.Total == 0) _usageAt = _time.GetTimestamp() - (long)((UsageInterval - ProgramsInterval).TotalSeconds * _time.TimestampFrequency);
        else if (now.Total > before.Total) _cpu = (int)Math.Round(100 * (1 - (now.Idle - before.Idle) / (double)(now.Total - before.Total)));
    }

    private bool IsDue(ref long? last, TimeSpan interval)
    {
        if (last is { } at && _time.GetElapsedTime(at) < interval) return false;
        last = _time.GetTimestamp();
        return true;
    }

    private static TimeSpan GetIdle()
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        // Ambos contadores vuelven a cero cada 49 días; la resta sin signo lo compensa.
        return GetLastInputInfo(ref input) == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - input.Tick));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Tick;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetLastInputInfo(ref LastInput input);
    [LibraryImport("kernel32.dll")]
    private static partial int GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [LibraryImport("kernel32.dll")]
    private static partial int GlobalMemoryStatusEx(ref MemoryStatus status);
}
