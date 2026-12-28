using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using RPClient.Core;

namespace RPClient.App.Controls;

/// <summary>Una combinación de teclas, guardada como <c>Control+Alt+P</c>.</summary>
public sealed record Shortcut(ModifierKeys Modifiers, Key Key)
{
    private static (ModifierKeys Modifier, string Name)[] Names =>
        [(ModifierKeys.Control, "Ctrl"), (ModifierKeys.Alt, "Alt"), (ModifierKeys.Shift, Texts.KeyShift), (ModifierKeys.Windows, "Win")];

    /// <summary>Mayús sola no basta: impediría escribir esa mayúscula en cualquier programa.</summary>
    public bool IsValid => (Modifiers & ~ModifierKeys.Shift) != 0
        && Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24 or >= Key.NumPad0 and <= Key.NumPad9
            or >= Key.PageUp and <= Key.Down or Key.Space or Key.Insert;

    public static Shortcut? Parse(string text)
    {
        var parts = text.Split('+');
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            if (!Enum.TryParse<ModifierKeys>(part, out var modifier)) return null;
            modifiers |= modifier;
        }
        return Enum.TryParse<Key>(parts[^1], out var key) && new Shortcut(modifiers, key) is { IsValid: true } shortcut ? shortcut : null;
    }

    public override string ToString() => string.Join('+', Names.Where(n => Modifiers.HasFlag(n.Modifier)).Select(n => n.Modifier.ToString()).Append(Key.ToString()));

    public string Display => string.Join(" + ", Names.Where(n => Modifiers.HasFlag(n.Modifier)).Select(n => n.Name).Append(KeyName));

    private string KeyName => Key switch
    {
        >= Key.D0 and <= Key.D9 => (Key - Key.D0).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => $"Num {Key - Key.NumPad0}",
        Key.Space => Texts.KeySpace,
        Key.Insert => "Insert",
        Key.PageUp => Texts.KeyPageUp,
        Key.PageDown => Texts.KeyPageDown,
        Key.Home => Texts.KeyHome,
        Key.End => Texts.KeyEnd,
        Key.Left => Texts.KeyLeft,
        Key.Right => Texts.KeyRight,
        Key.Up => Texts.KeyUp,
        Key.Down => Texts.KeyDown,
        _ => Key.ToString(),
    };
}

/// <summary>Campo que recoge una combinación de teclas en lugar de texto.</summary>
public sealed class ShortcutBox : TextBox
{
    public static readonly DependencyProperty ShortcutProperty = DependencyProperty.Register(nameof(Shortcut), typeof(string), typeof(ShortcutBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((ShortcutBox)d).Text = Controls.Shortcut.Parse((string)e.NewValue)?.Display ?? ""));

    public ShortcutBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
    }

    public string Shortcut { get => (string)GetValue(ShortcutProperty); set => SetValue(ShortcutProperty, value); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Tab y Mayús+Tab siguen sirviendo para moverse por la ventana.
        if (key is Key.Tab) return;
        e.Handled = true;
        if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None) Shortcut = "";
        else if (new Shortcut(Keyboard.Modifiers, key) is { IsValid: true } shortcut) Shortcut = shortcut.ToString();
    }
}
