using System.Globalization;

namespace ErgoBridgeSetup;

/// <summary>The few texts of this tool, German on a German Windows, otherwise English.</summary>
internal static class Tr
{
    /// <summary>Follows the current UI language (in ErgoWattControl: the app's language setting) unless set.</summary>
    public static bool German
    {
        get => _german ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        set => _german = value;
    }
    private static bool? _german;

    public static string T(string english, string german) => German ? german : english;

    public static string F(string english, string german, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(english, german), args);
}
