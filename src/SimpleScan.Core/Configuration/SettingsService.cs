using System.IO;
using System.Text.Json;
using SimpleScan.Core.Models;

namespace SimpleScan.Core.Configuration;

public class SettingsService
{
    /// <summary>The resolutions the app offers when a scanner does not report its own.</summary>
    public static readonly int[] StandardDpi = { 150, 200, 300, 600 };

    /// <summary>Resolutions any supported scanner may report, including 1200 DPI flatbeds.</summary>
    private static readonly int[] AllowedDpi = { 150, 200, 300, 600, 1200 };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string SettingsFilePath { get; }

    /// <summary>Why the last load or save did not fully succeed, or null when it did.</summary>
    public string? LastError { get; private set; }

    public SettingsService(string? customPath = null)
    {
        if (!string.IsNullOrEmpty(customPath))
        {
            SettingsFilePath = customPath;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "SimpleScan");
            SettingsFilePath = Path.Combine(folder, "settings.json");
        }
    }

    /// <summary>
    /// Puts a settings object back inside the values the app offers. A file can be edited by hand
    /// or left over from an older build, and a value the UI does not offer would leave a control
    /// showing a wrong state.
    /// </summary>
    public static void Validate(ScanSettings settings)
    {
        if (!AllowedDpi.Contains(settings.Dpi)) settings.Dpi = 300;

        if (!Enum.IsDefined(typeof(ScanColorMode), settings.ColorMode)) settings.ColorMode = ScanColorMode.Color;
        if (!Enum.IsDefined(typeof(DocumentSource), settings.Source)) settings.Source = DocumentSource.Flatbed;
        if (!Enum.IsDefined(typeof(ScanItemType), settings.ItemType)) settings.ItemType = ScanItemType.Document;
        if (!Enum.IsDefined(typeof(ScanPageSides), settings.PageSides)) settings.PageSides = ScanPageSides.OneSided;
        if (!Enum.IsDefined(typeof(ScanPageSize), settings.PageSize)) settings.PageSize = ScanPageSize.A4;
        if (!Enum.IsDefined(typeof(ScanPageSize), settings.OutputPageSize)) settings.OutputPageSize = ScanPageSize.Auto;
        if (!Enum.IsDefined(typeof(ScanOrientation), settings.OutputOrientation)) settings.OutputOrientation = ScanOrientation.Portrait;

        settings.Theme = settings.Theme switch
        {
            "light" or "dark" => settings.Theme,
            _ => "system"
        };

        settings.Backdrop = settings.Backdrop switch
        {
            "mica" or "acrylic" => settings.Backdrop,
            _ => "micaalt"
        };

        if (string.IsNullOrWhiteSpace(settings.DefaultSaveDirectory))
        {
            settings.DefaultSaveDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Scanned Documents");
        }

        if (string.IsNullOrWhiteSpace(settings.OcrLanguage)) settings.OcrLanguage = "en-US";

        settings.ImageFormat = string.Equals(settings.ImageFormat, "png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
        settings.JpegQuality = Math.Clamp(settings.JpegQuality, 1, 100);
    }

    public ScanSettings LoadSettings()
    {
        LastError = null;
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize<ScanSettings>(json, JsonOptions);
                if (settings != null)
                {
                    return settings;
                }
            }
        }
        catch (Exception ex)
        {
            LastError = "The saved settings could not be read, so the defaults are in use: " + ex.Message;
        }

        return new ScanSettings();
    }

    public bool SaveSettings(ScanSettings settings)
    {
        LastError = null;
        try
        {
            string? dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            string tempFile = SettingsFilePath + ".tmp";
            File.WriteAllText(tempFile, json);
            File.Move(tempFile, SettingsFilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            LastError = "The settings could not be saved: " + ex.Message;
            return false;
        }
    }
}
