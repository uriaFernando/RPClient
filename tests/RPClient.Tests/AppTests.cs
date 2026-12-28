using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using RPClient.App.ViewModels;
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

    private MainViewModel Create(string? discordName = null) =>
        new(_paths, _service, new(@"C:\RPClient.exe", "RPClient", _registryKey), _posted.Enqueue, _ => Task.FromResult(discordName));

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

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
