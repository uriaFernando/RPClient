using System.Globalization;
using System.Runtime.CompilerServices;

namespace RPClient.Tests;

internal static class TestLanguage
{
    /// <summary>Las pruebas comprueban los textos en español, también en un equipo en inglés como los de GitHub.</summary>
    [ModuleInitializer]
    internal static void Set() => CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("es-ES");
}
