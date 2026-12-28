using System.Diagnostics;
using System.Runtime.InteropServices;
using RPClient.Core.Live;

namespace RPClient.Windows;

/// <summary>Los programas abiertos y el que está en primer plano.</summary>
public static partial class Programs
{
    private const uint QueryLimitedInformation = 0x1000;
    private const string StoreAppHost = "ApplicationFrameHost";
    // Leer el nombre obliga a abrir el archivo, y no cambia mientras el programa está abierto.
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock NamesLock = new();

    /// <summary>Los que tienen ventana, para elegir uno de una lista.</summary>
    public static IReadOnlyList<ProgramRef> GetWithWindow()
    {
        var found = new Dictionary<string, ProgramRef>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId || process.MainWindowHandle == 0 || found.ContainsKey(process.ProcessName)) continue;
                if (process.ProcessName is not StoreAppHost && Describe(process.Id) is { } program) found[program.Process] = program;
            }
        }
        return [.. found.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static IReadOnlySet<string> GetOpen()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process) names.Add(process.ProcessName);
        }
        return names;
    }

    /// <summary>Los títulos de las ventanas visibles. En los navegadores, el de la pestaña activa.</summary>
    public static unsafe IReadOnlyList<string> GetWindowTitles()
    {
        var titles = new List<string>();
        var handle = GCHandle.Alloc(titles);
        try
        {
            EnumWindows(&OnWindow, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }
        return titles;

        [UnmanagedCallersOnly]
        static int OnWindow(nint window, nint parameter)
        {
            if (IsWindowVisible(window) == 0) return 1;
            var buffer = stackalloc char[512];
            var length = GetWindowText(window, buffer, 512);
            if (length > 0) ((List<string>)GCHandle.FromIntPtr(parameter).Target!).Add(new(buffer, 0, length));
            return 1;
        }
    }

    public static ProgramRef FromFile(string path) => new(Path.GetFileNameWithoutExtension(path), GetName(path));

    /// <summary>El programa en primer plano, o null si es RPClient o no se puede saber.</summary>
    public static ProgramRef? GetForeground()
    {
        var window = GetForegroundWindow();
        if (window == 0) return null;
        _ = GetWindowThreadProcessId(window, out var id);
        var program = id == Environment.ProcessId ? null : Describe((int)id);
        return program?.Process == StoreAppHost ? FindStoreApp(window, id) : program;
    }

    /// <summary>Las aplicaciones de la tienda se muestran dentro de una ventana de otro proceso.</summary>
    private static unsafe ProgramRef? FindStoreApp(nint window, uint host)
    {
        var search = (Host: host, Found: 0u);
        EnumChildWindows(window, &OnChild, (nint)(&search));
        return search.Found == 0 ? null : Describe((int)search.Found);

        [UnmanagedCallersOnly]
        static int OnChild(nint child, nint parameter)
        {
            var search = ((uint Host, uint Found)*)parameter;
            _ = GetWindowThreadProcessId(child, out var id);
            if (id == 0 || id == search->Host) return 1;
            search->Found = id;
            return 0;
        }
    }

    private static ProgramRef? Describe(int id) => GetPath(id) is { } path ? FromFile(path) : null;

    private static string GetName(string path)
    {
        lock (NamesLock)
        {
            if (Names.TryGetValue(path, out var known)) return known;
            string? name = null;
            try
            {
                name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Se usa el nombre del archivo.
            }
            return Names[path] = string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(path) : name;
        }
    }

    private static unsafe string? GetPath(int id)
    {
        // Con este permiso mínimo también se pueden consultar los programas abiertos como administrador.
        var handle = OpenProcess(QueryLimitedInformation, 0, id);
        if (handle == 0) return null;
        try
        {
            var buffer = stackalloc char[1024];
            var length = 1024;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) != 0 ? new(buffer, 0, length) : null;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> callback, nint parameter);
    [LibraryImport("user32.dll")]
    private static unsafe partial int EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint parameter);
    [LibraryImport("user32.dll")]
    private static partial int IsWindowVisible(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowText(nint window, char* text, int length);
    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, int inherit, int processId);
    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    private static unsafe partial int QueryFullProcessImageName(nint process, uint flags, char* path, ref int length);
}
