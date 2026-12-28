using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using RPClient.App.ViewModels;
using RPClient.Core;
using RPClient.Core.Live;
using RPClient.Core.Validation;
using RPClient.Discord;
using RPClient.Windows;

namespace RPClient.Tests;

/// <summary>El idioma es el mismo para toda la aplicación, así que estas pruebas no pueden coincidir con las demás.</summary>
[CollectionDefinition(nameof(LanguageTests), DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection(nameof(LanguageTests))]
public sealed partial class LanguageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 16, 5, 0, TimeSpan.Zero);

    public void Dispose() => Language.Apply("");

    [Fact]
    public void Cada_texto_esta_en_los_dos_idiomas_con_los_mismos_huecos()
    {
        var english = Read("");
        var spanish = Read("es");
        Assert.NotEmpty(english);
        Assert.Equal(english.Keys.Order(), spanish.Keys.Order());
        Assert.All(english, text => Assert.Equal(Holes(text.Value), Holes(spanish[text.Key])));

        static Dictionary<string, string> Read(string culture) =>
            Texts.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false)!
                .Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
        static IEnumerable<string> Holes(string text) => Hole().Matches(text).Select(m => m.Value).Order();
    }

    [Theory]
    [InlineData("en", "Settings", "{song}", "{days_until:2026-12-31}")]
    [InlineData("es", "Ajustes", "{cancion}", "{dias_hasta:31/12/2026}")]
    public void Los_textos_y_los_datos_siguen_el_idioma(string language, string settings, string song, string countdown)
    {
        Language.Apply(language);
        Assert.Equal(settings, Texts.Settings);
        Assert.Equal(song, TextTemplate.GetTokens(Now)[0].Text);
        Assert.Equal(countdown, TextTemplate.GetCountdown(Now));
        // Todo lo que se ofrece tiene que funcionar.
        Assert.All(TextTemplate.GetTokens(Now), t => Assert.True(TextTemplate.HasTokens(t.Text) && !TextTemplate.HasBadDate(t.Text)));
        Assert.All(TextTemplate.LinkTokens, t => Assert.True(TextTemplate.HasTokens(t.Text)));
        Assert.True(TextTemplate.IsWholeUrl(TextTemplate.LinkTokens[0].Text));
    }

    [Theory]
    [InlineData("en", "Aire 16:05 December 28 3")]
    [InlineData("es", "Aire 16:05 28 de diciembre 3")]
    public void Los_nombres_de_los_dos_idiomas_valen_siempre(string language, string expected)
    {
        Language.Apply(language);
        var data = new LiveData(Now) { Song = new("Aire", "Grupo", "") };
        Assert.Equal(expected, TextTemplate.Render("{song} {time} {date} {days_until:2026-12-31}", data, 128));
        Assert.Equal(expected, TextTemplate.Render("{Canción} {hora} {fecha} {dias_hasta:31/12/2026}", data, 128));
    }

    [Fact]
    public void Una_fecha_con_barras_solo_vale_en_espanol()
    {
        Assert.True(TextTemplate.HasBadDate("{days_until:03/04/2027}"));
        Assert.False(TextTemplate.HasBadDate("{dias_hasta:03/04/2027}"));
    }

    [Fact]
    public void Los_errores_salen_en_ingles()
    {
        Language.Apply("en");
        var issues = ProfileValidator.Validate(Samples.Minimal with { Details = "Hi", DetailsUrl = "ftp://a", Name = "" });
        Assert.Equal(["The profile needs a name.", "The details link must start with http:// or https://."], issues.Select(i => i.Message));
    }

    [Fact]
    public async Task Al_cambiar_de_idioma_se_actualiza_todo_y_se_recuerda()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"rpclient-{Guid.NewGuid():N}");
        await using var service = new PresenceService(new() { PipePrefix = FakeDiscord.NewPrefix() });
        MainViewModel Create() => new(new(folder), service, new SystemMonitor(), new(@"C:\RPClient.exe", rootKey: @"Software\RPClient.Tests.Language"), _ => { }, _ => Task.FromResult<string?>(null));
        try
        {
            var model = Create();
            model.NewApplicationId = Samples.AppId;
            model.AddApplication.Execute(null);
            model.Editor!.Details = "a";
            Assert.Equal("Activar", model.PublishLabel);

            var changes = 0;
            model.LanguageChanged += () => changes++;
            model.Language = "en";
            model.Language = "en";
            Assert.Equal(1, changes);
            Assert.Equal(("Activate", "Not active", "Nothing"), (model.PublishLabel, model.StatusText, model.Automation.Profiles[^1].Name));
            Assert.Equal("Details: must have 2 to 128 characters.", model.Editor.Issues[0].Message);
            model.Flush();

            Language.Apply("es");
            model = Create();
            Assert.Equal("Activate", model.PublishLabel);
            model.NewMusicProfile();
            Assert.Equal(("Music", "{song}", "{artist}"), (model.ProfileName, model.Editor!.Details, model.Editor.State));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Hole();
}
