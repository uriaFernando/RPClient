using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using RPClient.App.ViewModels;
using RPClient.Core;
using RPClient.Core.Automation;
using RPClient.Core.Live;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.Tests;

public sealed class AppTests : IAsyncLifetime
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), $"rpclient-{Guid.NewGuid():N}"));
    private readonly string _prefix = FakeDiscord.NewPrefix();
    private readonly string _registryKey = $@"Software\RPClient.Tests.{Guid.NewGuid():N}";
    // Hace de hilo de la interfaz: las acciones se ejecutan cuando la prueba espera.
    private readonly ConcurrentQueue<Action> _posted = new();
    private FakeDiscord _discord = null!;
    private PresenceService _service = null!;

    public Task InitializeAsync()
    {
        _discord = new(_prefix);
        _service = new(new() { PipePrefix = _prefix });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _service.DisposeAsync();
        await _discord.DisposeAsync();
        if (Directory.Exists(_paths.Root)) Directory.Delete(_paths.Root, recursive: true);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_registryKey, throwOnMissingSubKey: false);
    }

    private readonly FakeLive _live = new();

    private MainViewModel Create(string? discordName = null, UpdateChecker? updates = null) =>
        new(_paths, _service, _live, new(@"C:\RPClient.exe", "RPClient", _registryKey), _posted.Enqueue, _ => Task.FromResult(discordName), updates);

    private MainViewModel CreateReady()
    {
        var model = Create();
        model.NewApplicationId = Samples.AppId;
        model.AddApplication.Execute(null);
        model.Editor!.Details = "Probando";
        return model;
    }

    private void WaitFor(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            while (_posted.TryDequeue(out var action)) action();
            if (condition()) return;
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException();
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void La_primera_vez_se_pide_el_application_id_y_se_crea_un_perfil()
    {
        var model = Create("Mi juego");
        Assert.Equal(Screen.Welcome, model.Screen);
        Assert.False(model.CanCancelWelcome);

        model.NewApplicationId = "123";
        model.AddApplication.Execute(null);
        Assert.NotNull(model.NewApplicationError);

        model.NewApplicationId = $" {Samples.AppId} ";
        model.AddApplication.Execute(null);
        WaitFor(() => model.Applications[0].Name == "Mi juego");
        Assert.Equal(Screen.Editor, model.Screen);
        Assert.Equal("Mi juego", model.Editor!.CardName);

        var reopened = Create();
        Assert.Equal(Screen.Editor, reopened.Screen);
        Assert.Equal(Samples.AppId, reopened.Editor!.ApplicationId);
    }

    [Fact]
    public void El_nombre_de_discord_no_pisa_el_que_escribe_el_usuario()
    {
        var model = Create("De Discord");
        model.NewApplicationId = Samples.AppId;
        model.AddApplication.Execute(null);
        model.Applications[0].Name = "El mío";
        WaitFor(() => _posted.IsEmpty);
        Assert.Equal("El mío", model.Applications[0].Name);
    }

    [Fact]
    public void Los_cambios_de_un_perfil_activo_esperan_a_publicarse()
    {
        var model = CreateReady();
        Assert.True(model.PublishCurrent());
        WaitFor(() => model.StatusText == "Activo en Discord");
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);
        Assert.False(model.CanPublish);

        model.Editor!.Details = "Otra cosa";
        Assert.Equal("Activo, con cambios sin publicar", model.StatusText);
        Assert.Equal("Publicar cambios", model.PublishLabel);
        Assert.False(_discord.Activities.TryTake(out _, 300));

        model.PublishCurrent();
        Assert.Equal("Otra cosa", (string?)_discord.NextActivity()!["details"]);
        model.Stop();
        Assert.Equal("Sin activar", model.StatusText);
    }

    [Fact]
    public void Al_reabrir_se_recupera_lo_publicado_y_no_el_borrador()
    {
        var model = CreateReady();
        model.PublishCurrent();
        _discord.NextActivity();
        model.Editor!.Details = "Borrador";
        model.Flush();
        _service.Stop();
        // Sin esperar, el servicio puede no llegar a desconectarse y, con razón, no reenviar lo mismo.
        WaitFor(() => _service.Status.State == PresenceState.Stopped);

        var reopened = Create();
        reopened.ResumeLast();
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);
        Assert.Equal("Borrador", reopened.Editor!.Details);
        Assert.True(reopened.CanPublish);
    }

    [Fact]
    public void Un_perfil_con_errores_no_se_publica_y_lleva_al_campo()
    {
        var model = CreateReady();
        model.Editor!.AddButton.Execute(null);
        Assert.False(model.PublishCurrent());
        Assert.Equal(CardPart.Buttons, model.Editor.Part);
        Assert.Equal(StatusTone.Error, model.Tone);
        Assert.NotNull(model.Editor.Buttons[0].UrlError);
        Assert.False(model.IsRunning);
    }

    [Fact]
    public void El_interruptor_recuerda_el_ultimo_perfil()
    {
        var model = CreateReady();
        var first = model.Editor!.Profile.Id;
        model.Toggle();
        WaitFor(() => model.IsLive);
        model.NewProfile();
        model.CommitRename();
        model.Toggle();
        Assert.False(model.IsRunning);
        model.Toggle();
        Assert.Equal(first, model.RunningId);
        Assert.Equal(first, model.Editor.Profile.Id);
    }

    [Fact]
    public void Un_perfil_invalido_elegido_en_la_bandeja_pide_atencion()
    {
        var model = CreateReady();
        model.Editor!.Details = "x";
        var asked = 0;
        model.AttentionRequired += () => asked++;
        model.ShowSettings.Execute(null);
        model.Toggle();
        Assert.Equal(1, asked);
        Assert.Equal(Screen.Editor, model.Screen);
    }

    [Fact]
    public void Perfiles_duplicar_renombrar_eliminar_e_importar()
    {
        var model = CreateReady();
        model.DuplicateProfile();
        Assert.True(model.IsRenaming);
        model.RenameText = "Copia";
        model.CommitRename();
        Assert.Equal("Copia", model.ProfileName);
        Assert.Equal("Probando", model.Editor!.Details);

        var file = Path.Combine(_paths.Root, "exportado.json");
        model.ExportProfile(file);
        model.DeleteProfile();
        Assert.False(model.CanDeleteProfile);
        model.ImportProfile(file);
        Assert.Equal("Copia", model.ProfileName);

        File.WriteAllText(file, "{");
        model.ImportProfile(file);
        Assert.Equal(StatusTone.Error, model.Tone);
        Assert.Equal(2, Create().Profiles.Count);
    }

    [Fact]
    public void Eliminar_el_perfil_activo_retira_la_presencia()
    {
        var model = CreateReady();
        model.DuplicateProfile();
        model.PublishCurrent();
        model.DeleteProfile();
        Assert.False(model.IsRunning);
        Assert.Single(new ProfileStore(_paths.Profiles).LoadAll().Profiles);
    }

    [Fact]
    public void Las_opciones_que_se_anaden_se_pueden_quitar()
    {
        var editor = CreateReady().Editor!;
        Assert.False(editor.ShowDetailsUrl);
        editor.Reveal.Execute("DetailsUrl");
        editor.DetailsUrl = "https://example.com";
        Assert.True(editor.ShowDetailsUrl);
        editor.Remove.Execute("DetailsUrl");
        Assert.False(editor.ShowDetailsUrl);
        Assert.Equal("", editor.DetailsUrl);

        editor.AddButton.Execute(null);
        editor.AddButton.Execute(null);
        Assert.False(editor.CanAddButton);
        editor.Buttons[1].Label = "Segundo";
        editor.Buttons[0].Remove.Execute(null);
        Assert.Equal("Segundo", Assert.Single(editor.Profile.Buttons).Label);
        Assert.Equal("Botón 1", editor.Buttons[0].Title);
    }

    [Fact]
    public void Una_hora_mal_escrita_no_se_publica()
    {
        var model = CreateReady();
        var editor = model.Editor!;
        editor.TimeMode = TimestampMode.Custom;
        Assert.Null(editor.Errors["Timestamps"]);
        editor.EndDate = null;
        editor.StartTime = "25:00";
        Assert.NotNull(editor.StartTimeError);
        Assert.False(model.PublishCurrent());
        Assert.Equal(CardPart.Time, editor.Part);
        editor.StartTime = "9:05";
        Assert.Equal(new TimeSpan(9, 5, 0), editor.Profile.Timestamps.Start!.Value.LocalDateTime.TimeOfDay);
        Assert.True(model.PublishCurrent());
    }

    [Fact]
    public void Lo_que_se_edita_llega_al_perfil_y_a_la_tarjeta()
    {
        var editor = CreateReady().Editor!;
        editor.DisplayName = "Mi juego";
        editor.State = "En línea";
        editor.ShowParty = true;
        (editor.PartySize, editor.PartyMax) = ("2", "5");
        (editor.LargeSource, editor.LargeText, editor.LargeUrl) = ("grande", "Texto", "https://example.com/g");
        (editor.SmallSource, editor.SmallText, editor.SmallUrl) = ("mini", "Otro", "https://example.com/m");
        editor.SmallLive = LiveImage.Logo;
        editor.StatusDisplay = StatusDisplay.State;

        var profile = editor.Profile;
        Assert.Equal(new(2, 5), profile.Party);
        Assert.Equal(new() { Source = "grande", Text = "Texto", Url = "https://example.com/g" }, profile.LargeImage);
        Assert.Equal(new() { Source = "mini", Text = "Otro", Url = "https://example.com/m", PlayerLogo = true }, profile.SmallImage);
        Assert.Equal(("Mi juego", "En línea (2 de 5)", "Jugando a En línea"), (editor.CardName, editor.CardState, editor.MemberListText));

        var order = new HashSet<string>();
        foreach (var type in Enum.GetValues<ActivityType>())
        {
            editor.Type = type;
            order.Add(editor.CardType);
        }
        Assert.Equal(4, order.Count);

        editor.PartySize = "muchos";
        Assert.True(editor.PartErrors["State"]);
        editor.ShowParty = false;
        Assert.Null(editor.Profile.Party);
        // La lista de aplicaciones manda null mientras se actualiza.
        editor.ApplicationId = null;
        Assert.Equal(Samples.AppId, editor.ApplicationId);
    }

    [Fact]
    public void Una_regla_incompleta_dice_que_le_falta()
    {
        var automation = CreateReady().Automation;
        automation.AddRule.Execute(null);
        automation.Refresh();
        var rule = automation.Rules[0];
        Assert.Equal(RuleTrigger.Program, rule.Trigger);
        Assert.NotNull(rule.Problem);
        rule.Program = new("juego", "Juego");
        Assert.Equal((null, "Juego"), (rule.Problem, rule.ProgramName));

        rule.Trigger = RuleTrigger.Idle;
        rule.Minutes = "0";
        Assert.NotNull(rule.Problem);
        rule.Minutes = "15";
        Assert.Equal((null, 15), (rule.Problem, rule.Rule.IdleMinutes));

        rule.Trigger = RuleTrigger.Schedule;
        rule.From = "25:00";
        Assert.NotNull(rule.Problem);
        (rule.From, rule.To, rule.Days) = ("8:30", "14:00", RuleDays.Weekdays);
        Assert.Equal((null, new TimeOnly(8, 30), new TimeOnly(14, 0), RuleDays.Weekdays), (rule.Problem, rule.Rule.From, rule.Rule.To, rule.Rule.Days));

        rule.Profile = null;
        Assert.NotNull(rule.Rule.ProfileId);
        rule.Profile = automation.Profiles[^1];
        Assert.Null(rule.Rule.ProfileId);
    }

    [Fact]
    public void Los_ajustes_se_guardan()
    {
        var model = CreateReady();
        Assert.False(model.StartWithWindows);
        model.StartWithWindows = true;
        Assert.True(model.StartWithWindows);
        model.StartWithWindows = false;
        Assert.False(model.StartWithWindows);
        (model.ConnectOnLaunch, model.CloseToTray) = (!model.ConnectOnLaunch, !model.CloseToTray);
        model.Pipe = model.Pipes[2];
        model.Applications[0].Name = "Otro nombre";
        var expected = (model.ConnectOnLaunch, model.CloseToTray, model.Pipe.Number, "Otro nombre");
        model.Flush();

        model = Create();
        Assert.Equal(expected, (model.ConnectOnLaunch, model.CloseToTray, model.Pipe.Number, model.Applications[0].Name));
    }

    [Fact]
    public void Una_aplicacion_en_uso_no_se_puede_quitar()
    {
        var model = CreateReady();
        model.NewApplicationId = "987654321098765432";
        model.AddApplication.Execute(null);
        Assert.False(model.Applications[0].CanRemove);
        Assert.True(model.Applications[1].CanRemove);
        model.Applications[1].Remove.Execute(null);
        Assert.Single(model.Applications);
    }

    [Theory]
    [InlineData(ActivityType.Listening, 0, 180, "1:00 / 3:00", 1 / 3d)]
    [InlineData(ActivityType.Playing, 0, 180, "Quedan 2:00", null)]
    [InlineData(ActivityType.Playing, 0, null, "1:00", null)]
    [InlineData(ActivityType.Playing, null, 3720, "Quedan 1:01:00", null)]
    public void La_tarjeta_muestra_el_tiempo_como_discord(ActivityType type, int? start, int? end, string text, double? progress)
    {
        var origin = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var profile = Samples.Minimal with
        {
            Type = type,
            Timestamps = new() { Mode = TimestampMode.Custom, Start = start is { } s ? origin.AddSeconds(s) : null, End = end is { } e ? origin.AddSeconds(e) : null },
        };
        var time = CardTime.Describe(profile, origin.AddMinutes(1), null, null);
        Assert.Equal(text, time.Text);
        Assert.Equal(progress, time.Progress);
    }

    [Fact]
    public async Task El_portal_encuentra_imagenes_y_tolera_fallos()
    {
        var handler = new StubHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/assets")
            ? new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new[] { new { id = "42", name = "logo", type = 1 } })) }
            : new(HttpStatusCode.NotFound));
        var portal = new PortalClient(new(handler));
        Assert.Contains($"/{Samples.AppId}/42.png", (await portal.FindAssetAsync(Samples.AppId, "Logo"))!.AbsoluteUri);
        Assert.Null(await portal.FindAssetAsync(Samples.AppId, "otra"));
        Assert.Null(await portal.GetNameAsync(Samples.AppId));
    }

    // --- Datos en vivo y reglas ---

    private static Song Song(string title = "Himno", int length = 180) =>
        new(title, "Grupo", "Disco", DateTimeOffset.Now.AddSeconds(-30), DateTimeOffset.Now.AddSeconds(length - 30));

    [Fact]
    public void Los_datos_en_vivo_se_publican_y_se_actualizan_solos()
    {
        var model = CreateReady();
        model.Editor!.Details = "Oyendo {cancion}";
        Assert.False(model.Editor.HasDetails);
        Assert.Equal("Oyendo {cancion}", model.Editor.CardDetails);

        _live.Data = _live.Data with { Song = Song("Uno") };
        Assert.True(model.PublishCurrent());
        Assert.Equal("Oyendo Uno", (string?)_discord.NextActivity()!["details"]);
        _live.Data = _live.Data with { Song = Song("Dos") };
        model.Tick(visible: false);
        Assert.Equal("Oyendo Dos", (string?)_discord.NextActivity()!["details"]);
        Assert.Equal("Oyendo Dos", model.Editor.CardDetails);
        Assert.False(model.CanPublish);

        model.Tick(visible: false);
        Assert.False(_discord.Activities.TryTake(out _, 300));
    }

    [Fact]
    public void El_perfil_de_musica_viene_listo()
    {
        _live.Data = _live.Data with { Song = Song() with { Player = MusicPlayer.Spotify }, Cover = "https://covers.test/a", SongUrl = "https://open.spotify.com/track/1" };
        var model = CreateReady();
        model.Tick();
        Assert.False(_live.Asked.HasFlag(LiveNeeds.Cover));
        model.NewMusicProfile();
        model.Tick();
        Assert.True(_live.Asked.HasFlag(LiveNeeds.Cover));
        Assert.Equal("https://covers.test/a", model.Editor!.CardLargeSource);
        model.PublishCurrent();
        var activity = _discord.NextActivity()!;
        Assert.Equal(2, (int)activity["type"]!);
        Assert.Equal("Himno", (string?)activity["details"]);
        Assert.Equal("https://covers.test/a", (string?)activity["assets"]!["large_image"]);
        Assert.Equal("https://open.spotify.com/track/1", (string?)activity["assets"]!["large_url"]);
        Assert.Equal(MusicPlayer.Spotify.Logo, (string?)activity["assets"]!["small_image"]);
        Assert.Equal("Spotify", (string?)activity["assets"]!["small_text"]);
        Assert.Equal("Grupo", (string?)activity["state"]);
        Assert.Equal(180_000, (long)activity["timestamps"]!["end"]! - (long)activity["timestamps"]!["start"]!);
        Assert.True(model.Editor!.HasProgress);
    }

    [Fact]
    public void Las_alternativas_se_turnan_y_se_pueden_quitar()
    {
        var model = CreateReady();
        var editor = model.Editor!;
        editor.MoreDetails.Add.Execute(null);
        editor.MoreDetails.Items[0].Text = "Segundo";
        Assert.Equal("Segundo", editor.CardDetails);
        editor.MoreDetails.Items[0].Text = "x";
        Assert.NotNull(editor.MoreDetails.Items[0].Error);
        Assert.False(model.PublishCurrent());
        Assert.Equal(CardPart.Details, editor.Part);
        editor.MoreDetails.Items[0].Text = "Segundo";
        editor.RotationSeconds = 15;

        var start = _live.Data.Now;
        Assert.True(model.PublishCurrent());
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);
        _live.Data = _live.Data with { Now = start.AddSeconds(16) };
        model.Tick(visible: false);
        Assert.Equal("Segundo", (string?)_discord.NextActivity()!["details"]);
        Assert.Equal("Segundo", editor.CardDetails);
        _live.Data = _live.Data with { Now = start.AddSeconds(31) };
        model.Tick(visible: false);
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);

        editor.MoreDetails.Items[0].Remove.Execute(null);
        Assert.False(editor.Profile.Rotation.IsUsed);
        Assert.True(model.CanPublish);
    }

    /// <summary>Un perfil activo («Probando») y otro que una regla muestra mientras suena música.</summary>
    private (MainViewModel Model, Guid First, Guid Second) CreateWithRule()
    {
        var model = CreateReady();
        var first = model.Editor!.Profile.Id;
        model.NewProfile();
        model.CommitRename();
        model.Editor.Details = "Por la regla";
        var second = model.Editor.Profile.Id;
        model.ShowAutomation.Execute(null);
        model.Automation.AddRule.Execute(null);
        var rule = model.Automation.Rules[0];
        rule.Trigger = Core.Automation.RuleTrigger.Music;
        Assert.Equal(second, rule.Profile!.Id);
        Assert.True(model.Automation.IsEnabled);
        model.SelectProfile(first);
        return (model, first, second);
    }

    [Fact]
    public void Una_regla_cambia_el_perfil_y_luego_vuelve()
    {
        var (model, first, second) = CreateWithRule();
        model.PublishCurrent();
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);

        _live.Data = _live.Data with { Song = Song(), Now = _live.Data.Now.AddMinutes(1) };
        model.Tick(visible: false);
        Assert.Equal("Por la regla", (string?)_discord.NextActivity()!["details"]);
        Assert.Equal(second, model.RunningId);
        WaitFor(() => model.StatusText.StartsWith("Activo por una regla: "));

        _live.Data = _live.Data with { Song = null };
        model.Tick(visible: false);
        Assert.Equal("Probando", (string?)_discord.NextActivity()!["details"]);
        Assert.Equal(first, model.RunningId);
    }

    [Fact]
    public void Lo_elegido_a_mano_manda_hasta_que_cambia_la_regla()
    {
        var (model, first, second) = CreateWithRule();
        _live.Data = _live.Data with { Song = Song() };
        model.PublishCurrent();
        Assert.Equal(first, model.RunningId);
        model.Tick();
        Assert.Equal(first, model.RunningId);

        _live.Data = _live.Data with { Song = null };
        model.Tick();
        _live.Data = _live.Data with { Song = Song() };
        model.Tick();
        Assert.Equal(second, model.RunningId);

        // La música puede tardar un instante en leerse; no por eso es una regla nueva.
        model.Stop();
        _live.Data = _live.Data with { Song = null };
        model.ActivateProfile(first);
        _live.Data = _live.Data with { Song = Song(), Now = _live.Data.Now.AddSeconds(1) };
        model.Tick();
        Assert.Equal(first, model.RunningId);
        _live.Data = _live.Data with { Now = _live.Data.Now.AddMinutes(1) };
        model.Tick();
        Assert.Equal(first, model.RunningId);

        // El interruptor no elige perfil, así que las reglas se aplican desde el principio.
        model.Toggle();
        Assert.False(model.IsRunning);
        model.Toggle();
        Assert.Equal(second, model.RunningId);
    }

    [Fact]
    public void Los_cambios_en_el_perfil_de_una_regla_tambien_esperan_a_publicarse()
    {
        var (model, first, second) = CreateWithRule();
        model.PublishCurrent();
        _live.Data = _live.Data with { Song = Song(), Now = _live.Data.Now.AddMinutes(1) };
        model.Tick();
        model.SelectProfile(second);
        model.Editor!.Details = "Editado";
        Assert.Equal("Publicar cambios", model.PublishLabel);
        model.Tick();
        while (_discord.Activities.TryTake(out var sent, 300)) Assert.NotEqual("Editado", (string?)sent!["details"]);

        model.PublishCurrent();
        Assert.Equal("Editado", (string?)_discord.NextActivity()!["details"]);
        _live.Data = _live.Data with { Song = null };
        model.Tick();
        Assert.Equal(first, model.RunningId);
    }

    [Fact]
    public void Sin_regla_que_se_cumpla_se_puede_no_mostrar_nada()
    {
        var (model, _, second) = CreateWithRule();
        model.Automation.ShowWithoutRule = false;
        model.Toggle();
        Assert.True(model.IsRunning);
        Assert.Null(model.RunningId);
        Assert.StartsWith("En espera", model.StatusText);
        Assert.Equal("En espera", model.TrayStatus);
        Assert.Equal("Activar este", model.PublishLabel);

        _live.Data = _live.Data with { Song = Song() };
        model.Tick(visible: false);
        Assert.Equal(second, model.RunningId);
        model.Automation.Rules[0].Profile = model.Automation.Profiles[^1];
        Assert.Null(model.RunningId);
        Assert.Equal("En pausa por una regla", model.StatusText);
    }

    [Fact]
    public void El_perfil_de_musica_solo_se_ve_mientras_suena()
    {
        var (model, _, music) = CreateWithRule();
        model.Automation.ShowWithoutRule = false;
        Assert.True(model.Automation.NeedsStart);

        // Activarlo a mano es empezar a esperar a su regla, no mostrarlo sin música.
        model.SelectProfile(music);
        model.PublishCurrent();
        Assert.False(model.Automation.NeedsStart);
        Assert.True(model.IsRunning);
        Assert.Null(model.RunningId);
        Assert.False(model.CanPublish);

        for (var i = 0; i < 2; i++)
        {
            _live.Data = _live.Data with { Song = Song(), Now = _live.Data.Now.AddMinutes(1) };
            model.Tick(visible: false);
            Assert.Equal(music, model.RunningId);
            Assert.Equal("Por la regla", (string?)_discord.NextActivity()!["details"]);
            _live.Data = _live.Data with { Song = null };
            model.Tick(visible: false);
            Assert.Null(model.RunningId);
            WaitFor(() => _service.Status.State == PresenceState.Stopped);
        }

        model.Stop();
        Assert.True(model.Automation.NeedsStart);
        model.Automation.Start.Execute(null);
        Assert.True(model.IsRunning);
        Assert.Null(model.RunningId);
    }

    [Fact]
    public void Con_una_regla_activa_tambien_manda_lo_elegido_a_mano()
    {
        var (model, first, music) = CreateWithRule();
        model.Automation.AddRule.Execute(null);
        model.Automation.Rules[1].Trigger = Core.Automation.RuleTrigger.Idle;
        Assert.Equal(first, model.Automation.Rules[1].Profile!.Id);
        model.Automation.ShowWithoutRule = false;
        _live.Data = _live.Data with { Song = Song() };
        model.Toggle();
        Assert.Equal(music, model.RunningId);
        model.ActivateProfile(first);
        Assert.Equal(first, model.RunningId);
        _live.Data = _live.Data with { Song = null, Now = _live.Data.Now.AddMinutes(1) };
        model.Tick();
        Assert.Null(model.RunningId);
    }

    [Fact]
    public void La_plataforma_supuesta_se_guarda()
    {
        CreateReady().WebPlayer = "YouTube Music";
        Assert.Equal(MusicPlayer.YouTubeMusic, _live.WebPlayer);
        _live.WebPlayer = null;
        Assert.Equal("YouTube Music", Create().WebPlayer);
        Assert.Equal(MusicPlayer.YouTubeMusic, _live.WebPlayer);
    }

    [Fact]
    public void Las_reglas_se_guardan_se_ordenan_y_se_van_con_su_perfil()
    {
        var (model, first, second) = CreateWithRule();
        model.Automation.AddRule.Execute(null);
        var added = model.Automation.Rules[1];
        Assert.NotNull(added.Problem);
        added.Program = new("Code", "Visual Studio Code");
        Assert.Null(added.Problem);
        added.MoveUp.Execute(null);
        Assert.Equal("Visual Studio Code", model.Automation.Rules[0].ProgramName);

        added.Trigger = Core.Automation.RuleTrigger.Schedule;
        added.From = "25";
        Assert.NotNull(added.Problem);
        added.From = "8:30";
        Assert.Equal(new TimeOnly(8, 30), Create().Automation.Rules[0].Rule.From);

        model.SelectProfile(second);
        model.DeleteProfile();
        Assert.Equal(first, Assert.Single(model.Automation.Rules).Rule.ProfileId);
        Assert.Single(Create().Automation.Rules);
    }

    [Fact]
    public void Un_perfil_con_errores_no_se_muestra_por_una_regla()
    {
        var (model, first, second) = CreateWithRule();
        model.SelectProfile(second);
        model.Editor!.Details = "x";
        model.SelectProfile(first);
        model.PublishCurrent(byHand: false);
        _live.Data = _live.Data with { Song = Song() };
        model.Tick();
        Assert.Equal(first, model.RunningId);
        model.ShowAutomation.Execute(null);
        Assert.NotNull(model.Automation.Rules[0].Problem);
    }

    [Fact]
    public void El_atajo_pasa_por_los_perfiles_validos()
    {
        var model = CreateReady();
        var first = model.Editor!.Profile.Id;
        model.NewProfile();
        model.Editor.Details = "x";
        model.NewProfile();
        var third = model.Editor.Profile.Id;
        model.ActivateProfile(first);
        model.ActivateNext();
        Assert.Equal(third, model.RunningId);
        model.ActivateNext();
        Assert.Equal(first, model.RunningId);
    }

    [Fact]
    public void Los_programas_ocultos_y_los_atajos_se_guardan()
    {
        var model = CreateReady();
        model.HideProgram(new("secreto", "Secreto"));
        model.HideProgram(new("Secreto", "Otra vez"));
        Assert.Equal("secreto", Assert.Single(_live.Hidden));
        var changes = 0;
        model.ShortcutsChanged += () => changes++;
        model.ToggleShortcut = "Control+Alt+P";
        model.ReportShortcuts(false, true);
        Assert.NotNull(model.ToggleShortcutError);
        Assert.Equal(1, changes);

        _live.Hidden = [];
        Assert.Equal("Control+Alt+P", Create().ToggleShortcut);
        Assert.Single(_live.Hidden);
        model.ShowProgram.Execute(model.HiddenPrograms[0]);
        Assert.Empty(_live.Hidden);
    }

    [Theory]
    [InlineData("Control+Alt+P", "Ctrl + Alt + P")]
    [InlineData("Alt+D1", "Alt + 1")]
    [InlineData("Shift+P", null)]
    [InlineData("P", null)]
    [InlineData("Control+Tab", null)]
    [InlineData("", null)]
    public void Atajos_admitidos(string text, string? display)
    {
        var shortcut = App.Controls.Shortcut.Parse(text);
        Assert.Equal(display, shortcut?.Display);
        if (display is not null) Assert.Equal(text, shortcut!.ToString());
    }

    [Fact]
    public void Al_activar_ya_se_leen_los_datos_de_las_reglas()
    {
        var (model, _, second) = CreateWithRule();
        _live.Data = _live.Data with { Song = Song() };
        model.Tick(visible: false);
        model.Toggle();
        Assert.Equal(second, model.RunningId);
        Assert.Equal("Por la regla", (string?)_discord.NextActivity()!["details"]);
    }

    [Fact]
    public void El_filtro_de_videos_se_aplica_y_se_guarda()
    {
        var model = CreateReady();
        Assert.Equal(VideoFilter.All, model.Videos);
        model.Videos = VideoFilter.None;
        Assert.Equal(VideoFilter.None, _live.Videos);
        _live.Videos = VideoFilter.All;
        Assert.Equal(VideoFilter.None, Create().Videos);
        Assert.Equal(VideoFilter.None, _live.Videos);
        Assert.Equal(Enum.GetValues<VideoFilter>(), model.VideoFilters.Select(f => f.Value));
    }

    [Fact]
    public void Avisa_de_una_version_nueva_salvo_que_se_desactive()
    {
        var asked = 0;
        UpdateChecker Checker() => new(new(new StubHandler(_ => { asked++; return new() { Content = new StringContent("""{"tag_name":"v3.0.0"}""") }; })), "2.1.8");
        var model = Create(updates: Checker());
        Assert.Null(model.NewVersion);
        Assert.Contains("2.1.8", model.UpdatesHint);
        model.Tick(visible: false);
        WaitFor(() => model.NewVersion == "3.0.0");
        Assert.Contains("3.0.0", model.NewVersionHint);
        model.Tick();
        Assert.Equal(1, asked);

        model.CheckForUpdates = false;
        Assert.Null(model.NewVersion);
        Create(updates: Checker()).Tick();
        Assert.Equal(1, asked);
    }

    private sealed class FakeLive : ILiveSource
    {
        public LiveData Data { get; set; } = new(DateTimeOffset.Now);
        public IReadOnlyCollection<string> Hidden { get; set; } = [];
        // Como el de verdad, solo entrega lo que se le pide.
        public MusicPlayer? WebPlayer { get; set; }
        public VideoFilter Videos { get; set; }
        public LiveData Read(LiveNeeds needs)
        {
            Asked = needs;
            return Data with { Song = needs.HasFlag(LiveNeeds.Song) ? Data.Song : null, Cover = needs.HasFlag(LiveNeeds.Cover) ? Data.Cover : null };
        }
        public LiveNeeds Asked { get; private set; }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
