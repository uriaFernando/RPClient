using System.Globalization;

namespace RPClient.Core;

/// <summary>El idioma de los textos. Las fechas y los números de la ventana siguen la región de Windows.</summary>
public static class Language
{
    private static readonly CultureInfo System = CultureInfo.CurrentUICulture;

    /// <summary>Lo que no está traducido sale en inglés, que es el idioma base.</summary>
    public static CultureInfo Current { get; private set; } = Choose("");

    public static bool IsSpanish => Current.TwoLetterISOLanguageName == "es";

    /// <param name="code">«en», «es» o vacío para usar el de Windows.</param>
    public static void Apply(string code)
    {
        Current = Choose(code);
        Texts.Culture = Current;
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = Current;
    }

    private static CultureInfo Choose(string code)
    {
        var language = code.Length > 0 ? code : System.TwoLetterISOLanguageName;
        return CultureInfo.GetCultureInfo(language == "es" ? "es" : "en");
    }
}
