using Microsoft.Win32;

namespace RPClient.Windows;

public enum StartupState
{
    Disabled,
    Enabled,
    /// <summary>Registrado, pero desactivado por el usuario en el Administrador de tareas o en Configuración.</summary>
    BlockedByUser,
}

/// <summary>Inicio con Windows solo para el usuario actual; no requiere permisos de administrador.</summary>
public sealed class StartupRegistration(string executablePath, string valueName = "RPClient",
    string rootKey = @"Software\Microsoft\Windows\CurrentVersion")
{
    public const string MinimizedArgument = "--minimized";

    private readonly string _runKey = $@"{rootKey}\Run";
    private readonly string _approvedKey = $@"{rootKey}\Explorer\StartupApproved\Run";

    private string Command => $"\"{executablePath}\" {MinimizedArgument}";

    public StartupState GetState()
    {
        using var run = Registry.CurrentUser.OpenSubKey(_runKey);
        // Si el ejecutable se movió, la entrada antigua ya no sirve.
        if (run?.GetValue(valueName) as string != Command) return StartupState.Disabled;

        using var approved = Registry.CurrentUser.OpenSubKey(_approvedKey);
        // Windows guarda aquí la decisión del usuario: primer byte impar = desactivado.
        return approved?.GetValue(valueName) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1
            ? StartupState.BlockedByUser
            : StartupState.Enabled;
    }

    public void Enable()
    {
        using var run = Registry.CurrentUser.CreateSubKey(_runKey);
        run.SetValue(valueName, Command);
    }

    public void Disable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(_runKey, writable: true);
        run?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}
