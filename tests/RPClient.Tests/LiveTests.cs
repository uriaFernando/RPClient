using RPClient.Core;
using RPClient.Core.Automation;
using RPClient.Core.Live;
using RPClient.Core.Profiles;
using RPClient.Core.Storage;
using RPClient.Core.Validation;
using RPClient.Windows;

namespace RPClient.Tests;

public sealed class LiveTests
{
    // Miércoles.
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 9, 5, 0, TimeSpan.FromHours(1));
    private static readonly LiveData Data = new(Now)
    {
        App = "Bloc de notas",
        Song = new("Himno", "Grupo", "Disco", Now.AddMinutes(-1), Now.AddMinutes(2)),
        Cpu = 7,
        Memory = 42,
    };

    [Theory]
    [InlineData("{cancion} de {artista} ({album})", "Himno de Grupo (Disco)")]
    [InlineData("Usando {app}", "Usando Bloc de notas")]
    [InlineData("{hora}, {fecha}", "9:05, 30 de diciembre")]
    [InlineData("{cpu} y {ram}", "7 % y 42 %")]
    [InlineData("Faltan {dias_hasta:1/1/2027} días", "Faltan 2 días")]
    [InlineData("{dias_hasta:2027-01-01}", "2")]
    [InlineData("{dias_hasta:1/1/2020}", "0")]
    [InlineData("{Canción}", "Himno")]
    [InlineData("Sin datos {otro} {", "Sin datos {otro} {")]
    public void Los_datos_se_sustituyen(string text, string expected) => Assert.Equal(expected, TextTemplate.Render(text, Data, 128));

    [Theory]
    [InlineData("Oyendo {cancion}", "")]
    [InlineData("{cancion} - {hora}", "9:05")]
    [InlineData("{hora} · {artista}", "9:05")]
    public void Lo_que_falta_no_deja_restos(string text, string expected) => Assert.Equal(expected, TextTemplate.Render(text, new(Now), 128));

    [Fact]
    public void Un_texto_largo_se_recorta_sin_partir_emojis()
    {
        var song = Data with { Song = new(new string('a', 126) + "😀😀", "", "") };
        var text = TextTemplate.Render("{cancion}", song, 128);
        Assert.Equal(new string('a', 126) + "…", text);
    }

    [Fact]
    public void Solo_se_pide_lo_que_se_usa()
    {
        var profile = Samples.Minimal with { Details = "{cancion} {otro}", Rotation = new() { State = ["{cpu}"] } };
        Assert.Equal(LiveNeeds.Song | LiveNeeds.Usage, ProfileRenderer.GetNeeds(profile));
        Assert.Equal(LiveNeeds.None, ProfileRenderer.GetNeeds(Samples.Full));
        Assert.True(ProfileRenderer.HasLiveParts(Samples.Minimal with { State = "{hora}" }));
        Assert.False(ProfileRenderer.HasLiveParts(Samples.Full));
    }

    [Fact]
    public void Un_perfil_sin_datos_no_cambia() => Assert.True(Samples.Full.HasSamePresenceAs(ProfileRenderer.Render(Samples.Full, Data, Now)));

    [Fact]
    public void El_tiempo_de_la_cancion()
    {
        var profile = Samples.Minimal with { Timestamps = new() { Mode = TimestampMode.Song }, Details = "{artista}" };
        var rendered = ProfileRenderer.Render(profile, Data, Now);
        Assert.Equal((TimestampMode.Custom, Data.Song!.Start, Data.Song.End), (rendered.Timestamps.Mode, rendered.Timestamps.Start, rendered.Timestamps.End));
        Assert.Equal(TimestampMode.Automatic, ProfileRenderer.Render(profile, new(Now), Now).Timestamps.Mode);
        // Discord no admite un solo carácter.
        Assert.Equal("", ProfileRenderer.Render(profile, Data with { Song = Data.Song with { Artist = "U" } }, Now).Details);
    }

    [Theory]
    [InlineData(0, "a")]
    [InlineData(29, "a")]
    [InlineData(30, "b")]
    [InlineData(60, "a")]
    [InlineData(-10, "a")]
    public void Las_alternativas_vacias_no_cuentan(int seconds, string expected)
    {
        var rotation = new ProfileRotation { Seconds = 30, Details = [" ", "b"] };
        Assert.Equal(expected, ProfileRenderer.Pick("a", rotation.Details, ProfileRenderer.GetTurn(rotation, Now.AddSeconds(seconds), Now)));
    }

    [Fact]
    public void Se_avisa_de_datos_mal_escritos()
    {
        IReadOnlyList<ValidationIssue> Check(string text) => ProfileValidator.Validate(Samples.Minimal with { Details = text });
        Assert.Empty(Check("{cancion} {dias_hasta:31/12/2030}"));
        Assert.Equal(IssueSeverity.Warning, Assert.Single(Check("{cancoin}")).Severity);
        Assert.Equal(IssueSeverity.Error, Assert.Single(Check("{dias_hasta:mañana}")).Severity);
        Assert.Equal(IssueSeverity.Error, Assert.Single(ProfileValidator.Validate(Samples.Minimal with { Rotation = new() { Seconds = 1, Images = ["logo"] } })).Severity);
    }

    [Theory]
    [InlineData(RuleDays.Every, "9:00", "17:00", "2026-12-30T09:05", true)]
    [InlineData(RuleDays.Every, "9:00", "17:00", "2026-12-30T17:00", false)]
    [InlineData(RuleDays.Weekend, "9:00", "17:00", "2026-12-30T10:00", false)]
    [InlineData(RuleDays.Weekdays, "22:00", "6:00", "2027-01-02T02:00", true)] // madrugada del sábado: empezó el viernes
    [InlineData(RuleDays.Weekend, "22:00", "6:00", "2027-01-02T02:00", false)]
    [InlineData(RuleDays.Weekdays, "22:00", "6:00", "2027-01-02T23:00", false)]
    [InlineData(RuleDays.Weekdays, "22:00", "6:00", "2026-12-30T12:00", false)]
    [InlineData(RuleDays.Weekdays, "8:00", "8:00", "2026-12-30T03:00", true)]
    public void Reglas_por_horario(RuleDays days, string from, string to, string now, bool expected)
    {
        var rule = new Rule { Trigger = RuleTrigger.Schedule, Days = days, From = TimeOnly.Parse(from), To = TimeOnly.Parse(to) };
        Assert.Equal(expected, rule.IsMet(new(new DateTimeOffset(DateTime.Parse(now), TimeSpan.Zero))));
    }

    [Fact]
    public void Reglas_por_programa_musica_e_inactividad()
    {
        var data = new LiveData(Now) { Programs = new HashSet<string>(["code"], StringComparer.OrdinalIgnoreCase), Idle = TimeSpan.FromMinutes(10) };
        Assert.True(new Rule { Program = new("Code", "VS Code") }.IsMet(data));
        Assert.False(new Rule { Program = new("otro", "Otro") }.IsMet(data));
        Assert.False(new Rule().IsMet(data));
        Assert.False(new Rule { Trigger = RuleTrigger.Music }.IsMet(data));
        Assert.True(new Rule { Trigger = RuleTrigger.Music }.IsMet(Data));
        Assert.True(new Rule { Trigger = RuleTrigger.Idle, IdleMinutes = 10 }.IsMet(data));
        Assert.False(new Rule { Trigger = RuleTrigger.Idle, IdleMinutes = 11 }.IsMet(data));
    }

    [Fact]
    public void Se_guarda_todo_y_lo_antiguo_sigue_abriendo()
    {
        var root = Path.Combine(Path.GetTempPath(), $"rpclient-{Guid.NewGuid():N}");
        try
        {
            var store = new ProfileStore(root);
            var profile = Samples.Full with { Rotation = new() { Seconds = 60, Details = ["Otro"], Images = ["logo"] }, Timestamps = new() { Mode = TimestampMode.Song } };
            store.Save(profile);
            Assert.True(profile.HasSamePresenceAs(Assert.Single(store.LoadAll().Profiles)));
            Assert.False(profile.HasSamePresenceAs(profile with { Rotation = new() }));

            var settings = new SettingsStore(Path.Combine(root, "settings.json"));
            var rule = new Rule { Trigger = RuleTrigger.Schedule, From = new(22, 30), Program = new("Code", "VS Code"), ProfileId = profile.Id };
            settings.Save(new() { AutomationEnabled = true, Rules = [rule], HiddenPrograms = [new("a", "A")], NextShortcut = "Alt+N" });
            var loaded = settings.Load().Settings;
            Assert.Equal(rule, Assert.Single(loaded.Rules));
            Assert.Equal("Alt+N", loaded.NextShortcut);

            // Un archivo de la versión 1.0, sin nada de lo nuevo.
            File.WriteAllText(Path.Combine(root, "settings.json"), """{"applications":[],"connectOnLaunch":true,"closeToTray":false,"pipeNumber":null}""");
            loaded = settings.Load().Settings;
            Assert.Empty(loaded.Rules);
            Assert.True(loaded.ShowWithoutRule);
            Assert.False(loaded.CloseToTray);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Una_diferencia_minima_no_cuenta_como_salto()
    {
        var song = Data.Song!;
        var nudged = song with { Start = song.Start!.Value.AddSeconds(1), End = song.End!.Value.AddSeconds(1) };
        Assert.Same(song, MusicReader.Steady(nudged, song));
        var jumped = song with { Start = song.Start.Value.AddSeconds(30), End = song.End.Value.AddSeconds(30) };
        Assert.Same(jumped, MusicReader.Steady(jumped, song));
        var next = nudged with { Title = "Otra" };
        Assert.Same(next, MusicReader.Steady(next, song));
    }

    // --- Carátulas ---

    private sealed class FakeSource : ILiveSource
    {
        public Song? Song { get; set; }
        public IReadOnlyCollection<string> Hidden { get; set; } = [];
        public MusicPlayer? WebPlayer { get; set; }
        public VideoFilter Videos { get; set; }
        public LiveData Read(LiveNeeds needs) => new(Now) { Song = Song };
    }

    private sealed class FakeCatalog(Func<string, string?> answer) : HttpMessageHandler
    {
        public List<string> Queries { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var query = Uri.UnescapeDataString(request.RequestUri!.Query.Split("q=")[^1]);
            lock (Queries) Queries.Add(query);
            return answer(query) is { } json ? Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) }) : throw new HttpRequestException();
        }
    }

    private static string Tracks(params (string Artist, string Title, string Album, int Seconds, string Cover)[] tracks) =>
        System.Text.Json.JsonSerializer.Serialize(new { data = tracks.Select(t => new { title = t.Title, duration = t.Seconds, artist = new { name = t.Artist }, album = new { title = t.Album, cover_big = $"https://covers.test/{t.Cover}" } }) });

    private static string? FindCover(Song song, string answer, bool exists = true)
    {
        var source = new SongCatalog(new FakeSource { Song = song }, new(new FakeCatalog(_ => answer)));
        string? cover = null;
        SpinWait.SpinUntil(() => (cover = source.Read(LiveNeeds.Song | LiveNeeds.Cover).Cover) is not null, exists ? 10_000 : 500);
        return cover;
    }

    [Theory]
    [InlineData("Himno", "Grupo", "", "himno")]
    [InlineData("HIMNÓ (Official Video)", "Grupo - Topic", "", "himno")]
    [InlineData("Grupo - Himno [4K]", "Canal Oficial", "", "himno")]
    [InlineData("Himno", "Grupo, Otra", "En directo", "directo")]
    [InlineData("Himno", "Desconocidos", "", null)]
    [InlineData("Otra cosa", "Grupo", "", null)]
    public void La_caratula_es_la_de_la_cancion(string title, string artist, string album, string? expected) =>
        Assert.Equal(expected is null ? null : $"https://covers.test/{expected}", FindCover(new(title, artist, album), Tracks(
            ("Imitadores", "Himno", "Versiones", 180, "mal"), ("Grupo", "Himno nuevo", "Otro", 180, "nuevo"),
            ("Grupo", "Himno", "Disco", 180, "himno"), ("Grupo", "Himno", "En directo", 240, "directo")), exists: expected is not null));

    [Fact]
    public void Entre_versiones_iguales_decide_la_duracion() => Assert.Equal("https://covers.test/larga",
        FindCover(new("Himno", "Grupo", "", Now, Now.AddSeconds(241)), Tracks(("Grupo", "Himno", "A", 180, "corta"), ("Grupo", "Himno", "B", 240, "larga"))));

    [Fact]
    public async Task La_caratula_solo_se_busca_cuando_hace_falta_y_una_vez()
    {
        var catalog = new FakeCatalog(_ => Tracks());
        var source = new SongCatalog(new FakeSource { Song = Data.Song }, new(catalog));
        source.Read(LiveNeeds.Song);
        Assert.Empty(catalog.Queries);
        source.Read(LiveNeeds.Song | LiveNeeds.Cover);
        Assert.True(SpinWait.SpinUntil(() => catalog.Queries.Count == 2, 10_000));
        for (var i = 0; i < 20; i++)
        {
            Assert.Null(source.Read(LiveNeeds.Song | LiveNeeds.Cover).Cover);
            await Task.Delay(10);
        }
        Assert.Equal(["Grupo Himno", "Himno"], catalog.Queries);
    }

    [Fact]
    public async Task Sin_conexion_no_se_insiste_en_cada_lectura()
    {
        var catalog = new FakeCatalog(_ => null);
        var source = new SongCatalog(new FakeSource { Song = Data.Song }, new(catalog));
        source.Read(LiveNeeds.Song | LiveNeeds.Cover);
        Assert.True(SpinWait.SpinUntil(() => catalog.Queries.Count == 1, 10_000));
        for (var i = 0; i < 20; i++)
        {
            Assert.Null(source.Read(LiveNeeds.Song | LiveNeeds.Cover).Cover);
            await Task.Delay(10);
        }
        Assert.Single(catalog.Queries);
    }

    [Fact]
    public void La_caratula_sustituye_a_la_imagen_solo_mientras_hay()
    {
        var profile = Samples.Minimal with { LargeImage = new() { Source = "logo", SongCover = true, Text = "{album}" }, SmallImage = new() { Source = "mini" } };
        Assert.Equal(LiveNeeds.Song | LiveNeeds.Cover, ProfileRenderer.GetNeeds(profile));
        Assert.True(ProfileRenderer.HasLiveParts(profile));
        Assert.Equal("logo", ProfileRenderer.Render(profile, Data, Now).LargeImage.Source);
        var rendered = ProfileRenderer.Render(profile, Data with { Cover = "https://covers.test/a" }, Now);
        Assert.Equal(("https://covers.test/a", "Disco", "mini"), (rendered.LargeImage.Source, rendered.LargeImage.Text, rendered.SmallImage.Source));
        Assert.DoesNotContain(ProfileValidator.Validate(profile with { LargeImage = profile.LargeImage with { Source = "" } }), i => i.Field.StartsWith("LargeImage"));
    }

    // --- Vídeos que no son música ---

    [Theory]
    [InlineData("Spotify.exe", "", false, "Spotify", false)]
    [InlineData("Opera", "", false, "YouTube Music", false)]
    [InlineData("Opera", "", false, "YouTube", true)]
    [InlineData("Opera", "", false, null, true)]
    [InlineData("Opera", "Disco", false, null, false)]
    [InlineData("Chrome._crx_agimnkijcaahngcdmfeangaknmldooml", "", false, "YouTube", true)]
    [InlineData("vlc.exe", "", false, null, false)]
    [InlineData("vlc.exe", "", true, null, true)]
    [InlineData("4DF9E0F8.Netflix_mcm4njqhnhss8!Netflix.App", "", false, null, true)]
    [InlineData("AmazonVideo.PrimeVideo_pwbj9vvecjh7j!App", "Temporada 1", false, null, true)]
    public void Lo_que_puede_no_ser_musica(string app, string album, bool isVideo, string? player, bool expected) =>
        Assert.Equal(expected, PlayerDetector.MayBeVideo(app, player is null ? default : new(MusicPlayer.Find(player), true), album, isVideo));

    [Theory]
    // Así anuncia Opera GX una serie de Netflix.
    [InlineData("Netflix", "", "", "Netflix - Opera", null, true)]
    [InlineData("Netflix", "", "", "YouTube Music - Opera", null, true)]
    [InlineData("Un vídeo", "Un canal", "", "Correo - Opera", "YouTube Music", true)]
    // YouTube Music en un panel lateral.
    [InlineData("Himno", "Grupo", "Disco", "Correo - Opera", "YouTube Music", false)]
    [InlineData("Himno", "Grupo", "", "Himno | YouTube Music - Opera", "YouTube Music", false)]
    public void Suponer_una_plataforma_no_convierte_en_musica_lo_que_suena(string title, string artist, string album, string window, string? player, bool expected)
    {
        const string app = "OperaSoftware.OperaGXWebBrowser.1731420100";
        var detector = new PlayerDetector();
        // Tampoco cuenta que antes haya sonado música en el mismo navegador.
        foreach (var before in new[] { false, true })
        {
            if (before) detector.Detect(app, "Otra", "Grupo", () => ["Otra | YouTube Music - Opera"], null);
            var detected = detector.Detect(app, title, artist, () => [window], MusicPlayer.YouTubeMusic);
            Assert.Equal(player, detected.Player?.Name);
            Assert.Equal(expected, PlayerDetector.MayBeVideo(app, detected, album, false));
        }
    }

    [Theory]
    [InlineData("Himno (Official Video)", "Grupo", 200, true)]
    [InlineData("Himno", "Grupo", 0, true)]
    [InlineData("Reacción a Himno de Grupo", "Otro canal", 1200, false)]
    [InlineData("Cómo hacer una tortilla", "Cocina", 200, false)]
    public void De_los_videos_solo_quedan_las_canciones(string title, string artist, int seconds, bool expected)
    {
        var video = new Song(title, artist, "", Now, seconds == 0 ? null : Now.AddSeconds(seconds)) { IsUnsure = true };
        var catalog = new FakeCatalog(_ => Tracks(("Grupo", "Himno", "Disco", 180, "himno")));
        var source = new SongCatalog(new FakeSource { Song = video }, new(catalog)) { Videos = VideoFilter.Songs };
        Assert.Null(source.Read(LiveNeeds.Song).Song);
        // Con el equipo cargado, la búsqueda puede tardar en empezar.
        Assert.True(SpinWait.SpinUntil(() => catalog.Queries.Count > 0, 10_000));
        Assert.Equal(expected, SpinWait.SpinUntil(() => source.Read(LiveNeeds.Song).Song == video, expected ? 10_000 : 300));
    }

    [Theory]
    [InlineData("Grupo", false)]
    [InlineData("Grupo - Topic", true)]
    [InlineData("GrupoVEVO", true)]
    public void Lo_que_seguro_es_musica_no_se_consulta(string artist, bool isUnsure)
    {
        var catalog = new FakeCatalog(_ => null);
        var song = new Song("Himno", artist, "") { IsUnsure = isUnsure };
        Assert.Equal(song, new SongCatalog(new FakeSource { Song = song }, new(catalog)) { Videos = VideoFilter.Songs }.Read(LiveNeeds.Song).Song);
        Assert.Empty(catalog.Queries);
    }

    [Fact]
    public void Entre_canciones_se_conserva_la_anterior_mientras_se_busca()
    {
        using var answer = new ManualResetEventSlim();
        var time = new ManualTime(Now);
        var song = new Song("Himno", "Grupo", "");
        var inner = new FakeSource { Song = song };
        var source = new SongCatalog(inner, new(new FakeCatalog(_ => { answer.Wait(10_000); return Tracks(); })), time) { Videos = VideoFilter.Songs };
        source.Read(LiveNeeds.Song);
        inner.Song = new("Un vídeo", "Un canal", "") { IsUnsure = true };
        Assert.Equal(song, source.Read(LiveNeeds.Song).Song);
        time.Now += TimeSpan.FromSeconds(5);
        Assert.Null(source.Read(LiveNeeds.Song).Song);
        answer.Set();
        Assert.False(SpinWait.SpinUntil(() => source.Read(LiveNeeds.Song).Song is not null, 300));
    }

    // --- Versiones nuevas ---

    [Theory]
    [InlineData("2.1.8+abc", "v2.1.9", "2.1.9")]
    [InlineData("2.1.8", "v2.1.10", "2.1.10")]
    [InlineData("2.1.10", "v2.1.9", null)]
    [InlineData("2.1.8", "v2.1.8", null)]
    [InlineData("2.1.8", "otra cosa", null)]
    [InlineData("2.1.8", null, null)]
    public async Task Avisa_solo_de_versiones_posteriores(string installed, string? latest, string? expected)
    {
        var updates = new UpdateChecker(new(new FakeCatalog(_ => latest is null ? null : $$"""{"tag_name":"{{latest}}"}""")), installed);
        Assert.True(updates.IsDue);
        Assert.Equal(expected, await updates.FindNewerAsync());
        Assert.False(updates.IsDue);
    }

    [Fact]
    public async Task Las_versiones_se_consultan_una_vez_al_dia_y_antes_si_falla()
    {
        var (time, answer) = (new ManualTime(Now), (string?)null);
        var updates = new UpdateChecker(new(new FakeCatalog(_ => answer)), "2.1.8", time);
        await updates.FindNewerAsync();
        time.Now += TimeSpan.FromMinutes(11);
        Assert.True(updates.IsDue);
        answer = """{"tag_name":"v2.1.8"}""";
        await updates.FindNewerAsync();
        time.Now += TimeSpan.FromHours(23);
        Assert.False(updates.IsDue);
        time.Now += TimeSpan.FromHours(2);
        Assert.True(updates.IsDue);
        Assert.False(new UpdateChecker(new(), "2.1.0-dev+abc").IsDue);
    }

    // --- Reproductor y enlaces ---

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")]
    [InlineData("Chrome._crx_cinhimbnkkaeohfgghhklpknlkffjgod", "YouTube Music")]
    [InlineData("music.youtube.com-1A2B_xyz!App", "YouTube Music")]
    [InlineData("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", "Apple Music")]
    [InlineData("OperaSoftware.OperaGXWebBrowser.1731420100", null)]
    [InlineData("vlc.exe", null)]
    public void El_reproductor_por_su_programa(string app, string? expected) => Assert.Equal(expected, MusicPlayer.FromApp(app)?.Name);

    [Theory]
    [InlineData("Himno - YouTube - Opera", "YouTube")]
    [InlineData("(3) himno - YouTube — Mozilla Firefox", "YouTube")]
    [InlineData("Himno | YouTube Music - Opera", "YouTube Music")]
    [InlineData("Himno • Grupo - Google Chrome", "Spotify")]
    [InlineData("Stream Himno by Grupo | Listen online for free on SoundCloud", "SoundCloud")]
    [InlineData("Otra cosa - YouTube - Opera", null)]
    [InlineData("YouTube: Himno - Bloc de notas", null)]
    public void El_reproductor_por_la_ventana(string window, string? expected) => Assert.Equal(expected, MusicPlayer.FromWindow(window, "Himno")?.Name);

    [Fact]
    public void El_reproductor_del_navegador_se_recuerda_al_cambiar_de_pestana()
    {
        var detector = new PlayerDetector();
        string? Detect(string app, string song, string window, MusicPlayer? assumed = null) => detector.Detect(app, song, "Grupo", () => [window], assumed).Player?.Name;
        Assert.Null(Detect("Opera", "Uno", "Correo - Opera"));
        Assert.Equal("Spotify", Detect("Opera", "Uno", "Correo - Opera", MusicPlayer.Spotify));
        Assert.Equal("YouTube Music", Detect("Opera", "Uno", "YouTube Music - Opera"));
        Assert.Equal("YouTube Music", Detect("Opera", "Uno", "Correo - Opera", MusicPlayer.Spotify));
        Assert.Equal("YouTube Music", Detect("Opera", "Dos", "Correo - Opera"));
        Assert.Equal("Spotify", Detect("Opera", "Dos", "Correo - Opera", MusicPlayer.Spotify));
        // Fuera de un navegador no se miran las ventanas ni se supone nada.
        Assert.Null(detector.Detect("vlc.exe", "Uno", "Grupo", () => throw new InvalidOperationException(), MusicPlayer.Spotify).Player);
    }

    [Theory]
    [InlineData("https://ejemplo.com/a", "https://ejemplo.com/a")]
    [InlineData("{enlace_cancion}", "https://open.spotify.com/track/1")]
    [InlineData("https://ejemplo.com/?q={artista} {cancion}", "https://ejemplo.com/?q=Grupo%20%26%20Co Himno")]
    [InlineData("https://ejemplo.com/{ram}", "https://ejemplo.com/42%20%25")]
    [InlineData("https://ejemplo.com/{album}/{reproductor}", "")]
    public void Los_enlaces_se_completan(string url, string expected)
    {
        var data = Data with { SongUrl = "https://open.spotify.com/track/1", Song = Data.Song! with { Artist = "Grupo & Co" } };
        Assert.Equal(expected, TextTemplate.RenderUrl(url, data, 256));
        Assert.Equal(TextTemplate.HasTokens(url) ? "" : url, TextTemplate.RenderUrl(url, new(Now), 256));
    }

    [Theory]
    [InlineData("{enlace_cancion}", true)]
    [InlineData("https://ejemplo.com/{cancion}", true)]
    [InlineData("https://{enlace_cancion}", false)]
    [InlineData("{enlace_cancion}?a=1", false)]
    [InlineData("{cancion}", false)]
    public void Los_enlaces_con_datos_se_comprueban(string url, bool valid)
    {
        var profile = Samples.Minimal with { Details = "Hola", DetailsUrl = url, Buttons = [new("Escuchar {cancion} en {reproductor}", url)] };
        Assert.Equal(valid ? 0 : 2, ProfileValidator.Validate(profile).Count(i => i.Severity == IssueSeverity.Error));
    }

    [Fact]
    public void El_logo_y_los_botones_dependen_de_lo_que_suena()
    {
        var profile = Samples.Minimal with
        {
            SmallImage = new() { Source = "mini", PlayerLogo = true, Text = "{reproductor}" },
            Buttons = [new("Escuchar en {reproductor}", "{enlace_cancion}"), new("Web", "https://ejemplo.com")],
        };
        Assert.Equal(LiveNeeds.Song | LiveNeeds.Player | LiveNeeds.Link, ProfileRenderer.GetNeeds(profile));
        var silent = ProfileRenderer.Render(profile, new(Now), Now);
        Assert.Equal(("mini", ""), (silent.SmallImage.Source, silent.SmallImage.Text));
        Assert.Equal("Web", Assert.Single(silent.Buttons).Label);

        var playing = ProfileRenderer.Render(profile, Data with { Song = Data.Song! with { Player = MusicPlayer.YouTubeMusic }, SongUrl = "https://music.youtube.com/a" }, Now);
        Assert.Equal((MusicPlayer.YouTubeMusic.Logo, "YouTube Music"), (playing.SmallImage.Source, playing.SmallImage.Text));
        Assert.Equal(new ProfileButton("Escuchar en YouTube Music", "https://music.youtube.com/a"), playing.Buttons[0]);
    }

    [Theory]
    [InlineData("Spotify", """[{"spotify_track_ids":["abc123"]}]""", "https://open.spotify.com/track/abc123")]
    [InlineData("Spotify", """[{"spotify_track_ids":[]}]""", "https://open.spotify.com/search/Grupo%20Himno")]
    [InlineData("Spotify", null, "https://open.spotify.com/search/Grupo%20Himno")]
    [InlineData("YouTube Music", null, "https://music.youtube.com/search?q=Grupo%20Himno")]
    public void El_enlace_lleva_a_la_cancion(string player, string? answer, string expected)
    {
        var song = new Song("Himno", "Grupo - Topic", "") { Player = MusicPlayer.Find(player) };
        var source = new SongCatalog(new FakeSource { Song = song }, new(new FakeCatalog(_ => answer)));
        string? url = null;
        SpinWait.SpinUntil(() => (url = source.Read(LiveNeeds.Link).SongUrl) is not null, 10_000);
        Assert.Equal(expected, url);
        Assert.Null(source.Read(LiveNeeds.Song).SongUrl);
    }

    [Fact]
    public void Las_direcciones_de_las_plataformas_caben_en_Discord() => Assert.All(MusicPlayer.All, player =>
    {
        Assert.InRange(player.Logo.Length, 1, ProfileValidator.MaxImageSource);
        Assert.True(Uri.TryCreate(player.GetSearchUrl("ñ & x"), UriKind.Absolute, out _));
    });

    [Fact]
    public void El_equipo_se_puede_leer()
    {
        var monitor = new SystemMonitor();
        var data = monitor.Read(LiveNeeds.Programs | LiveNeeds.App | LiveNeeds.Usage);
        Assert.Contains(System.Diagnostics.Process.GetCurrentProcess().ProcessName, data.Programs);
        Assert.InRange(data.Memory!.Value, 0, 100);
        Assert.True(data.Idle >= TimeSpan.Zero);
        Assert.Null(monitor.Read(LiveNeeds.None).App);
    }
}
