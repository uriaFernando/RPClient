using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using RPClient.App;
using RPClient.App.Controls;
using RPClient.App.ViewModels;
using RPClient.Core;
using RPClient.Core.Automation;
using RPClient.Core.Live;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.Tests;

[CollectionDefinition(nameof(UiTests), DisableParallelization = true)]
public sealed class UiCollection : ICollectionFixture<UiThread>;

/// <summary>La interfaz de verdad, en una ventana fuera de la pantalla.</summary>
[Collection(nameof(UiTests))]
public sealed partial class UiTests(UiThread ui) : IDisposable
{
    private static readonly string[] OptionalFields = ["DetailsUrl", "StateUrl", "LargeText", "LargeUrl", "SmallText", "SmallUrl"];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"rpclient-{Guid.NewGuid():N}");
    private readonly PresenceService _service = new(new() { PipePrefix = FakeDiscord.NewPrefix() });
    private readonly FakeSource _live = new();
    private MainWindow? _window;

    public void Dispose()
    {
        ui.Run(() =>
        {
            _window?.CloseForReplacement();
            CardImage.Loader = null;
            Field.ReadLive = () => new(DateTimeOffset.Now);
        });
        _service.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        Language.Apply("es");
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    public void Todas_las_pantallas_se_dibujan_en_su_idioma_y_sin_errores(string language) => ui.Run(() =>
    {
        using var errors = new BindingErrors();
        var model = Open(ready: false, language);
        var texts = new HashSet<string>();
        void Look()
        {
            UiThread.Pump();
            texts.UnionWith(All<TextBlock>().Select(t => t.Text));
        }

        Look();
        AddApplication(model);
        var editor = model.Editor!;
        foreach (var part in Enum.GetValues<CardPart>())
        {
            editor.Part = part;
            Look();
            Assert.Contains(editor.PartTitle, texts);
        }

        // Con todo lo opcional a la vista.
        foreach (var name in OptionalFields) editor.Reveal.Execute(name);
        editor.MoreDetails.Add.Execute(null);
        editor.MoreState.Add.Execute(null);
        editor.MoreImages.Add.Execute(null);
        editor.AddButton.Execute(null);
        editor.ShowParty = true;
        editor.TimeMode = TimestampMode.Custom;
        (editor.LargeLive, editor.SmallLive) = (LiveImage.Cover, LiveImage.Logo);
        foreach (var part in Enum.GetValues<CardPart>())
        {
            editor.Part = part;
            Look();
        }

        model.ShowAutomation.Execute(null);
        Look();
        foreach (var trigger in Enum.GetValues<RuleTrigger>())
        {
            model.Automation.AddRule.Execute(null);
            model.Automation.Rules[^1].Trigger = trigger;
        }
        Look();
        model.ShowSettings.Execute(null);
        model.HideProgram(new("juego", "Juego"));
        Look();

        Assert.Empty(errors.Messages);
        var wrong = TextsOnlyIn(language == "es" ? "" : "es", language == "es" ? "es" : "");
        Assert.Empty(texts.Intersect(wrong));
    });

    [Fact]
    public void Un_dato_en_vivo_se_inserta_donde_esta_el_cursor() => ui.Run(() =>
    {
        var editor = Open().Editor!;
        editor.Details = "Oigo  hoy";
        UiThread.Pump();
        var field = All<Field>().First(f => f is { IsVisible: true, CanInsert: true });
        var input = (TextBox)field.Template.FindName("Input", field);
        input.Select(5, 0);

        var menu = field.CreateInsertMenu();
        Assert.Contains(menu.Items.Cast<MenuItem>(), i => TextOf(i).SequenceEqual(["Aire", "Canción"]));
        Choose(menu, 0);
        Assert.Equal("Oigo {cancion} hoy", editor.Details);

        // De una cuenta atrás queda seleccionada la fecha, que es lo que hay que cambiar.
        input.Select(0, input.Text.Length);
        Choose(menu, menu.Items.Cast<MenuItem>().ToList().FindIndex(i => TextOf(i).Contains(Texts.TokenCountdown)));
        Assert.StartsWith("{dias_hasta:", editor.Details);
        Assert.Equal(editor.Details["{dias_hasta:".Length..^1], input.SelectedText);
    });

    [Fact]
    public void Un_enlace_en_vivo_sustituye_a_la_direccion() => ui.Run(() =>
    {
        var editor = Open().Editor!;
        editor.AddButton.Execute(null);
        editor.Part = CardPart.Buttons;
        UiThread.Pump();
        var field = All<Field>().First(f => f is { IsVisible: true, IsLink: true });
        Choose(field.CreateInsertMenu(), 0);
        Assert.Equal("{enlace_cancion}", editor.Buttons[0].Url);
    });

    [Fact]
    public void Los_menus_se_abren_desde_su_boton_con_letra_legible() => ui.Run(() =>
    {
        var model = Open();
        model.NewMusicProfile();
        UiThread.Pump();
        // El botón «⋯» usa una fuente que solo tiene iconos: el menú no debe heredarla.
        var button = (Button)_window!.FindName("MoreButton");
        var menu = _window.CreateMoreMenu();
        Menus.Open(menu, button);
        UiThread.WaitFor(() => menu.IsLoaded);
        var body = (FontFamily)Application.Current.FindResource("Body");
        Assert.NotEqual(body.Source, button.FontFamily.Source);
        Assert.All(menu.Items.OfType<MenuItem>().SelectMany(i => ((Panel)i.Header).Children.OfType<TextBlock>()), t => Assert.Equal(body.Source, t.FontFamily.Source));
        menu.IsOpen = false;

        Assert.Equal([Texts.Rename, Texts.Duplicate, Texts.Export, Texts.Delete], menu.Items.OfType<MenuItem>().Select(i => TextOf(i).Single()));
        Choose(menu, 1);
        Assert.Equal(3, model.Profiles.Count);

        var profiles = _window.CreateProfilesMenu();
        Assert.Equal(model.Profiles.Select(p => p.Name), profiles.Items.OfType<MenuItem>().Take(3).Select(i => TextOf(i)[^1]));
        Choose(profiles, 0);
        Assert.Equal(model.Profiles[0].Id, model.Editor!.Profile.Id);
    });

    [Fact]
    public void El_nombre_del_perfil_se_cambia_con_el_teclado() => ui.Run(() =>
    {
        var model = Open();
        var box = (TextBox)_window!.FindName("RenameBox");
        void Rename(string name, Key key)
        {
            model.BeginRename();
            UiThread.Pump();
            box.Text = name;
            Press(box, key);
        }

        Rename("Trabajo", Key.Enter);
        Assert.Equal("Trabajo", model.ProfileName);
        Rename("Otro", Key.Escape);
        Assert.Equal("Trabajo", model.ProfileName);
    });

    [Fact]
    public void Cerrar_la_ventana_la_deja_en_la_bandeja_o_pide_salir() => ui.Run(() =>
    {
        var model = Open();
        var (exits, closed) = (0, false);
        _window!.ExitRequested += () => exits++;
        _window.Closed += (_, _) => closed = true;

        model.CloseToTray = false;
        _window.Close();
        Assert.Equal((1, false), (exits, closed));

        model.CloseToTray = true;
        _window.Close();
        Assert.Equal((1, true), (exits, closed));
        _window = null;
    });

    [Fact]
    public void Los_botones_de_la_ventana_hacen_lo_suyo() => ui.Run(() =>
    {
        Open();
        var maximize = (Button)_window!.FindName("MaximizeButton");
        Click(maximize);
        Assert.Equal((WindowState.Maximized, Texts.Restore), (_window.WindowState, NameOf(maximize)));
        Click(maximize);
        Assert.Equal((WindowState.Normal, Texts.Maximize), (_window.WindowState, NameOf(maximize)));
        Click(All<Button>().First(b => NameOf(b) == Texts.Minimize));
        Assert.Equal(WindowState.Minimized, _window.WindowState);
    });

    [Fact]
    public void Elegir_un_programa_abre_la_lista_de_los_abiertos() => ui.Run(() =>
    {
        var model = Open();
        model.ShowAutomation.Execute(null);
        model.Automation.AddRule.Execute(null);
        UiThread.Pump();
        Click(All<Button>().First(b => b is { IsVisible: true, DataContext: RuleViewModel } && TextIn(b).Contains(Texts.ChooseProgram)));
        CloseMenus();

        ProgramRef? chosen = null;
        var menu = Menus.CreateProgramMenu(p => chosen = p);
        Assert.Equal(Texts.BrowseOther, TextOf((MenuItem)menu.Items[^1]!).Single());
        if (menu.Items.Count == 1) return; // En un equipo sin ventanas abiertas no hay nada que elegir.
        Choose(menu, 0);
        Assert.Equal(TextOf((MenuItem)menu.Items[0]!).Single(), chosen!.Name);
    });

    [Fact]
    public void Se_ven_las_ventanas_y_los_programas_abiertos() => ui.Run(() =>
    {
        Open();
        _window!.Title = "Ventana de prueba";
        Assert.Contains("Ventana de prueba", Programs.GetWindowTitles());
        using var own = Process.GetCurrentProcess();
        Assert.Contains(own.ProcessName, Programs.GetOpen());
        // Depende de lo que haya en primer plano, que puede no ser nada.
        Assert.True(Programs.GetForeground() is null or { Process.Length: > 0, Name.Length: > 0 });
        Assert.Equal(new("no-existe", "no-existe"), Programs.FromFile(@"C:\no-existe.exe"));
    });

    [Fact]
    public void La_bandeja_activa_cambia_de_perfil_y_abre_la_ventana() => ui.Run(() =>
    {
        var model = Open();
        model.Editor!.Details = "Probando";
        model.NewMusicProfile();
        var (opened, exited) = (0, 0);
        var before = Windows();
        using (var tray = new TrayIcon(model, () => opened++, () => exited++))
        {
            var menu = tray.CreateMenu();
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal([.. model.Profiles.Select(p => p.Name), Texts.OpenRPClient, Texts.Quit], items.Skip(1).Select(i => TextOf(i)[^1]));

            Click(items[0]);
            Assert.True(model.IsRunning);
            Click(items[1]);
            Assert.Equal(model.Profiles[0].Id, model.MarkedId);
            Click(items[0]);
            Assert.False(model.IsRunning);
            Click(items[^2]);
            Click(items[^1]);
            Assert.Equal((1, 1), (opened, exited));

            // Lo que envía Windows al pulsar el icono.
            foreach (var window in Windows().Except(before)) SendMessage(window, 0x8001, 1, 0x202);
            Assert.Equal(2, opened);
        }
        Assert.Empty(Windows().Except(before));
    });

    [Fact]
    public void Los_atajos_actuan_y_avisan_si_estan_ocupados() => ui.Run(() =>
    {
        var model = Open();
        model.Editor!.Details = "Probando";
        var before = Windows();
        using var shortcuts = new Shortcuts(model);
        var window = Assert.Single(Windows().Except(before));
        // Los atajos son de todo el equipo, y otro programa puede tener ya alguno.
        foreach (var key in Enumerable.Range(13, 12))
        {
            model.ToggleShortcut = $"Control+Alt+Shift+F{key}";
            if (model.ToggleShortcutError is null) break;
        }
        Assert.Null(model.ToggleShortcutError);

        SendMessage(window, 0x0312, 1, 0);
        Assert.True(model.IsRunning);
        SendMessage(window, 0x0312, 2, 0);
        Assert.True(model.IsRunning);
        SendMessage(window, 0x0312, 1, 0);
        Assert.False(model.IsRunning);

        model.NextShortcut = model.ToggleShortcut;
        Assert.Equal((null, Texts.ShortcutDuplicate), (model.ToggleShortcutError, model.NextShortcutError));
    });

    [Fact]
    public void El_campo_de_atajos_solo_acepta_combinaciones() => ui.Run(() =>
    {
        var model = Open();
        model.ToggleShortcut = "Control+Alt+P";
        model.ShowSettings.Execute(null);
        UiThread.Pump();
        var box = All<ShortcutBox>().First();
        Assert.Equal("Ctrl + Alt + P", box.Text);
        Press(box, Key.A, preview: true);
        Assert.Equal("Control+Alt+P", model.ToggleShortcut);
        Press(box, Key.Delete, preview: true);
        Assert.Equal(("", ""), (model.ToggleShortcut, box.Text));
    });

    [Fact]
    public void Las_imagenes_se_cargan_del_portal_o_de_una_direccion() => ui.Run(() =>
    {
        var web = new FakeWeb();
        using var http = new HttpClient(web);
        CardImage.Loader = new(http, new(http));
        var image = new CardImage { ApplicationId = Samples.AppId, Address = "sin terminar" };
        image.Address = "logo";
        UiThread.WaitFor(() => image.Source is not null);
        Assert.DoesNotContain(web.Asked, u => u.Contains("terminar"));

        image.Address = "https://example.com/foto.png";
        Assert.Null(image.Source);
        UiThread.WaitFor(() => image.Source is not null);
        image.Address = "";
        Assert.Null(image.Source);
    });

    [Theory]
    [InlineData("https://example.com/rota.png")]
    [InlineData("https://example.com/404.png")]
    [InlineData("ftp://example.com/foto.png")]
    [InlineData("https://")]
    [InlineData("no esta")]
    public async Task Una_imagen_que_no_se_puede_mostrar_queda_vacia(string source)
    {
        using var http = new HttpClient(new FakeWeb());
        var loader = new ImageLoader(http, new(http));
        Assert.Null(await loader.LoadAsync(Samples.AppId, source, default));
        Assert.Null(await loader.LoadAsync("sin id", "logo", default));
    }

    [Fact]
    public void El_tema_cambia_todos_los_colores() => ui.Run(() =>
    {
        var (light, dark) = (new ResourceDictionary(), new ResourceDictionary());
        Palette.Apply(light, dark: false);
        Palette.Apply(dark, dark: true);
        Assert.Equal(light.Keys.Cast<string>().Order(), dark.Keys.Cast<string>().Order());
        if (SystemParameters.HighContrast) return; // Con contraste alto mandan los colores de Windows.
        Assert.All(light.Keys.Cast<string>(), k => Assert.NotEqual(((SolidColorBrush)light[k]).Color, ((SolidColorBrush)dark[k]).Color));
    });

    [Fact]
    public void Con_la_ultima_version_no_hay_aviso() => ui.Run(() =>
    {
        var web = new FakeWeb();
        Open(updates: new(new(web), "3.0.0"));
        Assert.Contains(web.Asked, u => u.EndsWith("/releases/latest"));
        Assert.False(All<Button>().Single(b => b.Name == "UpdateButton").IsVisible);
    });

    [Fact]
    public void Una_version_nueva_se_avisa_arriba() => ui.Run(() =>
    {
        var model = Open(updates: new(new(new FakeWeb()), "2.1.8"));
        var button = All<Button>().Single(b => b.Name == "UpdateButton");
        UiThread.WaitFor(() => button.IsVisible);
        Assert.Contains("Nueva versión", TextIn(button));
        Assert.Contains("3.0.0", (string)button.ToolTip);
        // También en las demás pantallas.
        model.ShowSettings.Execute(null);
        UiThread.Pump();
        Assert.True(button.IsVisible);
        model.CheckForUpdates = false;
        UiThread.Pump();
        Assert.False(button.IsVisible);
    });

    private MainViewModel Open(bool ready = true, string language = "es", UpdateChecker? updates = null)
    {
        var post = SynchronizationContext.Current!;
        var model = new MainViewModel(new(_folder), _service, _live, new(@"C:\RPClient.exe", rootKey: $@"Software\RPClient.Tests.{Guid.NewGuid():N}"),
            action => post.Post(_ => action(), null), _ => Task.FromResult<string?>(null), updates);
        model.Language = language;
        Field.ReadLive = () => _live.Read(default);
        if (ready) AddApplication(model);
        _window = new(model) { Left = -4000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        _window.Show();
        UiThread.Pump();
        return model;
    }

    private static void AddApplication(MainViewModel model)
    {
        model.NewApplicationId = Samples.AppId;
        model.AddApplication.Execute(null);
    }

    private IEnumerable<T> All<T>() where T : DependencyObject => Under<T>(_window!);

    private static IEnumerable<T> Under<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) yield return found;
            foreach (var inner in Under<T>(child)) yield return inner;
        }
    }

    private static IEnumerable<string> TextIn(DependencyObject parent) => Under<TextBlock>(parent).Select(t => t.Text);
    private static List<string> TextOf(MenuItem item) => [.. ((Panel)item.Header).Children.OfType<TextBlock>().Select(t => t.Text)];
    private static string NameOf(DependencyObject element) => System.Windows.Automation.AutomationProperties.GetName(element);

    private static void Choose(ContextMenu menu, int index) => Click((MenuItem)menu.Items.OfType<MenuItem>().ElementAt(index));

    private static void Click(MenuItem item)
    {
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        UiThread.Pump();
    }

    private static void Click(Button button)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        UiThread.Pump();
    }

    private static void Press(UIElement element, Key key, bool preview = false)
    {
        element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(element), 0, key)
        {
            RoutedEvent = preview ? Keyboard.PreviewKeyDownEvent : Keyboard.KeyDownEvent,
        });
        UiThread.Pump();
    }

    private static void CloseMenus()
    {
        foreach (var menu in PresentationSource.CurrentSources.OfType<HwndSource>().SelectMany(s => s.RootVisual is { } root ? Under<ContextMenu>(root) : []).ToList())
            menu.IsOpen = false;
        UiThread.Pump();
    }

    private static List<nint> Windows() => [.. PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => !s.IsDisposed).Select(s => s.Handle)];

    /// <summary>Los textos de un idioma que no existen en el otro.</summary>
    private static IEnumerable<string> TextsOnlyIn(string language, string other)
    {
        return Read(language).Except(Read(other));

        static IEnumerable<string> Read(string culture) =>
            Texts.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false)!
                .Cast<DictionaryEntry>().Select(e => (string)e.Value!);
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, int message, nint first, nint second);

    private sealed class FakeSource : ILiveSource
    {
        public IReadOnlyCollection<string> Hidden { get; set; } = [];
        public MusicPlayer? WebPlayer { get; set; }
        public VideoFilter Videos { get; set; }
        public LiveData Read(LiveNeeds needs) => new(DateTimeOffset.Now) { Song = new("Aire", "Grupo", "Disco"), SongUrl = "https://example.com/aire", App = "Bloc", Cpu = 5, Memory = 40 };
    }

    /// <summary>Un portal con una sola imagen, y una web con fotos buenas y malas.</summary>
    private sealed class FakeWeb : HttpMessageHandler
    {
        private static readonly byte[] Pixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            lock (Asked) Asked.Add(url);
            if (url.Contains("404")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            HttpContent content = new ByteArrayContent(url.Contains("rota") ? [1, 2, 3] : Pixel);
            if (url.EndsWith("/releases/latest")) content = new StringContent("""{"tag_name":"v3.0.0"}""");
            if (url.EndsWith("/assets")) content = new StringContent("""[{"id":"1","name":"logo","type":1}]""");
            return Task.FromResult(new HttpResponseMessage { Content = content });
        }
    }

    /// <summary>Recoge los enlaces del XAML que fallan, que si no solo dejan un hueco en la pantalla.</summary>
    private sealed class BindingErrors : TraceListener
    {
        public BindingErrors()
        {
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
            PresentationTraceSources.DataBindingSource.Listeners.Add(this);
        }

        public List<string> Messages { get; } = [];

        public override void Write(string? message) { /* Es solo el principio de la línea. */ }
        public override void WriteLine(string? message) => Messages.Add(message ?? "");

        protected override void Dispose(bool disposing)
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(this);
            base.Dispose(disposing);
        }
    }
}
