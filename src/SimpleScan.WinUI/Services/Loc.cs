using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.Globalization;

namespace SimpleScan.WinUI.Services;

/// <summary>
/// Interface text through the Windows resource system (MRT Core). The strings live in
/// Strings\&lt;language&gt;\Resources.resw, so XAML labels bound with x:Uid and text built in code
/// both read the same file, and a language the app has no file for simply shows English.
/// </summary>
public static class Loc
{
    private static ResourceLoader? _loader;

    private static ResourceLoader? Loader
    {
        get
        {
            if (_loader != null) return _loader;

            try
            {
                _loader = new ResourceLoader();
            }
            catch (Exception ex)
            {
                // A build without resources.pri must still open a window.
                App.Log("Resources are not available: " + ex.Message);
                _loader = null;
            }

            return _loader;
        }
    }

    /// <summary>
    /// The text for a key, or the fallback when the resource is missing. A missing string is a
    /// translation gap, never a crash.
    /// </summary>
    public static string Get(string key, string fallback)
    {
        try
        {
            string value = Loader?.GetString(key) ?? string.Empty;
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>Formats a translated string that carries placeholders.</summary>
    public static string Format(string key, string fallback, params object?[] arguments)
    {
        string pattern = Get(key, fallback);
        try
        {
            return string.Format(pattern, arguments);
        }
        catch
        {
            return fallback;
        }
    }

    private static string _language = "en";

    /// <summary>The interface language the app is using: "en" or "ar".</summary>
    public static string Language => _language;

    /// <summary>
    /// Sets the interface language. The Windows application language is what the resource files are
    /// chosen by; it is remembered here as well so the layout direction never depends on a call that
    /// can fail.
    /// </summary>
    public static void SetLanguage(string? language)
    {
        _language = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";

        try
        {
            ApplicationLanguages.PrimaryLanguageOverride = _language;
        }
        catch (Exception ex)
        {
            App.Log("The application language could not be set: " + ex.Message);
        }
    }

    public static bool IsRightToLeft => string.Equals(_language, "ar", StringComparison.OrdinalIgnoreCase);

    public static Microsoft.UI.Xaml.FlowDirection Direction =>
        IsRightToLeft ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight;
}
