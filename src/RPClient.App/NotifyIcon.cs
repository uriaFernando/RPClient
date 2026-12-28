using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RPClient.App;

/// <summary>Un icono junto al reloj. WPF no los incluye, y añadir WinForms solo para esto ocupa más que toda la aplicación.</summary>
public sealed class NotifyIcon : IDisposable
{
    private const int Add = 0, Modify = 1, Delete = 2;
    private const int HasMessage = 1, HasIcon = 2, HasTooltip = 4;
    private const int Message = 0x8001, LeftButtonUp = 0x202, RightButtonUp = 0x205;
    private const int SmallIconWidth = 49;
    private const int MaxTooltip = 127;

    private readonly HwndSource _window = new(new HwndSourceParameters("RPClient.Tray") { WindowStyle = 0, Width = 0, Height = 0 });
    private readonly int _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private IntPtr _icon;
    private string _tooltip = "";

    public NotifyIcon() => _window.AddHook(OnMessage);

    public event Action? LeftClick;
    public event Action? RightClick;

    /// <param name="icon">Lo devuelve <see cref="LoadIcon"/>.</param>
    public void Show(IntPtr icon, string tooltip)
    {
        (_icon, _tooltip) = (icon, tooltip.Length > MaxTooltip ? tooltip[..MaxTooltip] : tooltip);
        var data = CreateData();
        // Falla si aún no está puesto, o si el Explorador no estaba listo la primera vez.
        if (!Shell_NotifyIcon(Modify, ref data)) Shell_NotifyIcon(Add, ref data);
    }

    public void Dispose()
    {
        var data = CreateData();
        Shell_NotifyIcon(Delete, ref data);
        _window.Dispose();
    }

    /// <summary>Elige el tamaño que mejor encaja con la escala de la pantalla. Hay que liberarlo con <see cref="FreeIcon"/>.</summary>
    public static IntPtr LoadIcon(string name)
    {
        using var stream = Application.GetResourceStream(new($"/RPClient;component/Assets/{name}.ico", UriKind.Relative)).Stream;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);

        var size = GetSystemMetrics(SmallIconWidth);
        // Un .ico empieza con su número de imágenes y una ficha de 16 bytes por cada una; un ancho de 0 significa 256.
        var images = Enumerable.Range(0, BitConverter.ToUInt16(file, 4)).Select(i => 6 + 16 * i)
            .Select(at => (Width: file[at] == 0 ? 256 : file[at], Length: BitConverter.ToInt32(file, at + 8), Offset: BitConverter.ToInt32(file, at + 12)))
            .OrderBy(i => i.Width).ToList();
        var best = images.Find(i => i.Width >= size) is { Length: > 0 } found ? found : images[^1];
        return CreateIconFromResourceEx(file[best.Offset..(best.Offset + best.Length)], best.Length, true, 0x30000, size, size, 0);
    }

    public static void FreeIcon(IntPtr icon)
    {
        if (icon != IntPtr.Zero) DestroyIcon(icon);
    }

    private NotifyIconData CreateData() => new()
    {
        Size = Marshal.SizeOf<NotifyIconData>(),
        Window = _window.Handle,
        Id = 1,
        Flags = HasMessage | HasIcon | HasTooltip,
        CallbackMessage = Message,
        Icon = _icon,
        Tooltip = _tooltip,
    };

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Si el Explorador se reinicia, pierde los iconos y pide que se vuelvan a poner.
        if (message == _taskbarCreated && _icon != IntPtr.Zero) Show(_icon, _tooltip);
        else if (message == Message && lParam == LeftButtonUp) LeftClick?.Invoke();
        else if (message == Message && lParam == RightButtonUp) RightClick?.Invoke();
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr Window;
        public int Id;
        public int Flags;
        public int CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tooltip;
        public int State;
        public int StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(int action, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconFromResourceEx(byte[] image, int length, [MarshalAs(UnmanagedType.Bool)] bool isIcon, int version, int width, int height, int flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
