using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace RPClient.App.Controls;

/// <summary>Campo de texto con su etiqueta, su aviso o error y, si es opcional, una X para quitarlo.</summary>
public sealed class Field : Control
{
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

    private static DependencyProperty Register(string name, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(string), typeof(Field), new PropertyMetadata(null, changed));

    private static void OnMessageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (Field)d;
        field.Message = field.Error ?? field.Warning ?? field.Hint;
    }
}
