using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RPClient.App.Controls;

/// <summary>Iconos de la fuente de Windows.</summary>
public static class Glyphs
{
    public const string Check = "\uE73E";
    public const string Add = "\uE710";
    public const string Import = "\uE896";
    public const string Rename = "\uE8AC";
    public const string Copy = "\uE8C8";
    public const string Export = "\uE898";
    public const string Delete = "\uE74D";
}

public static class Menus
{
    /// <summary>Un menú hereda la letra del botón que lo abre; aquí se fija para que un botón de icono no la cambie.</summary>
    public static ContextMenu Create(double minWidth) => new()
    {
        MinWidth = minWidth,
        FontFamily = (FontFamily)Application.Current.FindResource("Body"),
        FontSize = 14,
    };

    public static MenuItem Item(string text, string? glyph, Action run, string? trailing = null, string? color = null)
    {
        // Un TextBlock evita que «_» en el nombre de un perfil se interprete como tecla de acceso.
        var header = new DockPanel();
        if (trailing is not null)
        {
            var note = new TextBlock { Text = trailing, FontSize = 12, Margin = new(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Good");
            DockPanel.SetDock(note, Dock.Right);
            header.Children.Add(note);
        }
        header.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left });

        var item = new MenuItem
        {
            Header = header,
            Icon = glyph is null ? null : new TextBlock { Text = glyph, FontSize = 14, FontFamily = (FontFamily)Application.Current.FindResource("Icons") },
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        if (color is not null)
        {
            header.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, color);
            (item.Icon as TextBlock)?.SetResourceReference(TextBlock.ForegroundProperty, color);
        }
        System.Windows.Automation.AutomationProperties.SetName(item, trailing is null ? text : $"{text}, {trailing}");
        item.Click += (_, _) => run();
        return item;
    }
}
