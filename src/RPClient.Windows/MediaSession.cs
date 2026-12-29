using System.Runtime.InteropServices;

namespace RPClient.Windows;

/// <summary>Un programa que aparece en los controles multimedia de Windows.</summary>
/// <remarks>
/// Llama directamente a <c>Windows.Media.Control</c>. La librería oficial que lo envuelve ocupa 25 MB, más que el resto de
/// la aplicación. Los números de cada llamada son su posición en la interfaz, fijada en los metadatos de Windows.
/// </remarks>
internal sealed unsafe partial class MediaSession : IDisposable
{
    private const string ManagerClass = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
    private static readonly Guid ManagerStatics = new("2050c4ee-11a0-57de-aed7-c97c70338245");
    private static readonly Guid AsyncInfo = new("00000036-0000-0000-c000-000000000046");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);
    // Por si Windows reinicia el servicio y la conexión deja de recibir cambios sin dar ningún error.
    private static readonly TimeSpan ManagerLifetime = TimeSpan.FromMinutes(10);
    private const int Playing = 4;
    private const int Video = 2;
    private static readonly Lock s_lock = new();
    private static nint s_mta;
    private static ComObject s_manager;
    private static long s_managerExpiresAt;

    private readonly ComObject _session;

    private MediaSession(ComObject session)
    {
        _session = session;
        AppId = session.GetString(6);
    }

    /// <summary>Por ejemplo, «Spotify.exe».</summary>
    public string AppId { get; }

    public bool IsPlaying
    {
        get
        {
            using var info = _session.GetObject(9);
            return !info.IsNull && info.GetValue<int>(7) == Playing;
        }
    }

    /// <summary>El programa dice que es un vídeo. Muchos no lo indican, y los navegadores siempre dicen que es música.</summary>
    public bool IsVideo
    {
        get
        {
            using var info = _session.GetObject(9);
            if (info.IsNull) return false;
            using var type = info.GetObject(8);
            return !type.IsNull && type.GetValue<int>(6) == Video;
        }
    }

    public void Dispose() => _session.Dispose();

    /// <summary>Las sesiones abiertas, con la principal delante.</summary>
    /// <exception cref="COMException">Windows no ha podido responder.</exception>
    public static IReadOnlyList<MediaSession> GetAll()
    {
        lock (s_lock)
        {
            if (s_mta == 0) Check(CoIncrementMTAUsage(out s_mta));
            var sessions = new List<MediaSession>();
            try
            {
                var manager = GetManager();
                Add(sessions, manager.GetObject(6));
                using var list = manager.GetObject(7);
                var count = list.GetValue<uint>(7);
                for (var i = 0u; i < count; i++) Add(sessions, list.GetItem(i));
            }
            catch
            {
                sessions.ForEach(s => s.Dispose());
                CloseManager();
                throw;
            }
            return sessions;
        }

        static void Add(List<MediaSession> sessions, ComObject session)
        {
            if (!session.IsNull) sessions.Add(new(session));
        }
    }

    public (string Title, string Artist, string Album) GetMedia()
    {
        using var operation = _session.GetObject(7);
        using var media = Wait(operation);
        return media.IsNull ? ("", "", "") : (media.GetString(6).Trim(), media.GetString(9).Trim(), media.GetString(10).Trim());
    }

    /// <summary>Cuándo empezó y cuándo acabará; null si el reproductor no lo dice.</summary>
    public (DateTimeOffset?, DateTimeOffset?) GetTimes()
    {
        using var timeline = _session.GetObject(8);
        if (timeline.IsNull) return (null, null);
        var (first, last, position, updated) = (timeline.GetValue<long>(6), timeline.GetValue<long>(7), timeline.GetValue<long>(10), timeline.GetValue<long>(11));
        if (last <= first || updated <= 0) return (null, null);
        var start = DateTimeOffset.FromFileTime(updated) - TimeSpan.FromTicks(position - first);
        return (start, start + TimeSpan.FromTicks(last - first));
    }

    /// <summary>
    /// Siempre la misma conexión: Windows sigue avisando de cada cambio a las sesiones de todas las que se han pedido, aunque ya
    /// se hayan liberado. Con una por consulta, a las pocas horas cada cambio de canción ocupaba varios núcleos unos segundos.
    /// </summary>
    private static ComObject GetManager()
    {
        if (!s_manager.IsNull && Environment.TickCount64 < s_managerExpiresAt) return s_manager;
        CloseManager();
        s_manager = OpenManager();
        s_managerExpiresAt = Environment.TickCount64 + (long)ManagerLifetime.TotalMilliseconds;
        return s_manager;
    }

    private static void CloseManager()
    {
        s_manager.Dispose();
        s_manager = default;
    }

    private static ComObject OpenManager()
    {
        Check(WindowsCreateString(ManagerClass, ManagerClass.Length, out var name));
        nint factory;
        try
        {
            Check(RoGetActivationFactory(name, ManagerStatics, out factory));
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
        using var statics = new ComObject(factory);
        using var operation = statics.GetObject(6);
        return Wait(operation);
    }

    /// <summary>Se llama desde un hilo de fondo y Windows responde en milisegundos, así que basta con esperar.</summary>
    private static ComObject Wait(ComObject operation)
    {
        using var info = operation.As(AsyncInfo);
        var deadline = Environment.TickCount64 + (long)Timeout.TotalMilliseconds;
        while (info.GetValue<int>(7) == 0)
        {
            if (Environment.TickCount64 > deadline) throw new COMException("Windows no responde.");
            Thread.Sleep(1);
        }
        return operation.GetObject(8);
    }

    private static void Check(int result)
    {
        if (result < 0) throw new COMException(null, result);
    }

    /// <summary>Un objeto de Windows, que hay que liberar. Cada llamada se busca por su posición en la tabla de la interfaz.</summary>
    private readonly struct ComObject(nint pointer) : IDisposable
    {
        public bool IsNull => pointer == 0;

        private void** Methods => *(void***)pointer;

        public T GetValue<T>(int method) where T : unmanaged
        {
            T value = default;
            Check(((delegate* unmanaged[Stdcall]<nint, void*, int>)Methods[method])(pointer, &value));
            return value;
        }

        public ComObject GetObject(int method) => new(GetValue<nint>(method));

        public ComObject GetItem(uint index)
        {
            nint item;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Methods[6])(pointer, index, &item));
            return new(item);
        }

        public string GetString(int method)
        {
            var text = GetValue<nint>(method);
            try
            {
                return new(WindowsGetStringRawBuffer(text, out var length), 0, (int)length);
            }
            finally
            {
                _ = WindowsDeleteString(text);
            }
        }

        public ComObject As(Guid id)
        {
            Check(Marshal.QueryInterface(pointer, in id, out var other));
            return new(other);
        }

        public void Dispose()
        {
            if (pointer != 0) Marshal.Release(pointer);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoIncrementMTAUsage(out nint cookie);
    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint name, in Guid id, out nint factory);
    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, int length, out nint result);
    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint text);
    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(nint text, out uint length);
}
