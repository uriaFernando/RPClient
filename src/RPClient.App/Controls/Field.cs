using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using RPClient.Core;
using RPClient.Core.Live;

namespace RPClient.App.Controls;

/// <summary>Campo de texto con su etiqueta, su aviso o error y, si se pide, una X para quitarlo y un menú para insertar datos en vivo.</summary>
[TemplatePart(Name = InputPart, Type = typeof(TextBox))]
[TemplatePart(Name = InsertPart, Type = typeof(Button))]
public sealed class Field : Control
{
    private const string InputPart = "Input";
    private const string InsertPart = "Insert";
    private TextBox? _input;

    static Field()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(Field), new FrameworkPropertyMetadata(typeof(Field)));
        FocusableProperty.OverrideMetadata(typeof(Field), new FrameworkPropertyMetadata(false));
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(Field),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, null, null, false, UpdateSourceTrigger.PropertyChanged));
    public static readonly DependencyProperty LabelProperty = Register(nameof(Label));
    public static readonly DependencyProperty PlaceholderProperty = Register(nameof(Placeholder));
    public static readonly DependencyProperty ErrorProperty = Register(nameof(Error), OnMessageChanged);
    public static readonly DependencyProperty WarningProperty = Register(nameof(Warning), OnMessageChanged);
    public static readonly DependencyProperty HintProperty = Register(nameof(Hint), OnMessageChanged);
    public static readonly DependencyProperty MessageProperty = Register(nameof(Message));
    public static readonly DependencyProperty RemoveLabelProperty = Register(nameof(RemoveLabel));
    public static readonly DependencyProperty RemoveParameterProperty = Register(nameof(RemoveParameter));
    public static readonly DependencyProperty RemoveCommandProperty = DependencyProperty.Register(nameof(RemoveCommand), typeof(ICommand), typeof(Field));

    public static readonly DependencyProperty CanInsertProperty = DependencyProperty.Register(nameof(CanInsert), typeof(bool), typeof(Field));

    public static readonly DependencyProperty IsLinkProperty = DependencyProperty.Register(nameof(IsLink), typeof(bool), typeof(Field));

    /// <summary>Los valores que se enseñan en el menú junto a cada dato.</summary>
    public static Func<LiveData> ReadLive { get; set; } = () => new(DateTimeOffset.Now);

    public bool CanInsert { get => (bool)GetValue(CanInsertProperty); set => SetValue(CanInsertProperty, value); }
    /// <summary>El campo es una dirección, así que se ofrecen los datos que sirven en una.</summary>
    public bool IsLink { get => (bool)GetValue(IsLinkProperty); set => SetValue(IsLinkProperty, value); }
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string? Placeholder { get => (string?)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public string? Error { get => (string?)GetValue(ErrorProperty); set => SetValue(ErrorProperty, value); }
    public string? Warning { get => (string?)GetValue(WarningProperty); set => SetValue(WarningProperty, value); }
    public string? Hint { get => (string?)GetValue(HintProperty); set => SetValue(HintProperty, value); }
    /// <summary>Lo más importante que haya que decir: el error, el aviso o la ayuda.</summary>
    public string? Message { get => (string?)GetValue(MessageProperty); private set => SetValue(MessageProperty, value); }
    public string? RemoveLabel { get => (string?)GetValue(RemoveLabelProperty); set => SetValue(RemoveLabelProperty, value); }
    public string? RemoveParameter { get => (string?)GetValue(RemoveParameterProperty); set => SetValue(RemoveParameterProperty, value); }
    public ICommand? RemoveCommand { get => (ICommand?)GetValue(RemoveCommandProperty); set => SetValue(RemoveCommandProperty, value); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _input = (TextBox)GetTemplateChild(InputPart);
        var insert = (Button)GetTemplateChild(InsertPart);
        // En el estilo se quedaría con el idioma de la primera vez que se usó.
        insert.Content = Texts.InsertLive;
        insert.Click += (_, _) => Menus.Open(CreateInsertMenu(), insert);
    }

    public ContextMenu CreateInsertMenu()
    {
        var menu = Menus.Create(280);
        var data = ReadLive();
        foreach (var token in IsLink ? TextTemplate.LinkTokens : TextTemplate.GetTokens(data.Now))
        {
            var value = TextTemplate.Render(token.Text, data, 24);
            menu.Items.Add(Menus.Item(token.Label, null, () => Insert(token.Text), value.Length > 0 ? value : Texts.NoDataNow, trailingColor: "Muted"));
        }
        return menu;
    }

    private void Insert(string token)
    {
        if (_input is not { } input) return;
        // Una dirección completa sustituye a lo que hubiera, como el «https://» de los botones nuevos.
        if (TextTemplate.IsWholeUrl(token)) input.SelectAll();
        var start = input.SelectionStart;
        input.SelectedText = token;
        // Se espera a que el menú se cierre; si no, recuperaría el foco.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            input.Focus();
            // De los datos con parámetro, como la fecha, queda seleccionada la parte que hay que cambiar.
            var parameter = token.IndexOf(':') + 1;
            input.Select(parameter == 0 ? start + token.Length : start + parameter, parameter == 0 ? 0 : token.Length - parameter - 1);
        });
    }

    private static DependencyProperty Register(string name, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(string), typeof(Field), new PropertyMetadata(null, changed));

    private static void OnMessageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (Field)d;
        field.Message = field.Error ?? field.Warning ?? field.Hint;
    }
}
