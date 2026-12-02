using System.IO;
using System.Text.Json;
using SimpleScan.Core.Models;

namespace SimpleScan.Core.Configuration;

public class SettingsService
{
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
