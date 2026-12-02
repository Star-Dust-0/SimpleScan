using System.Text.Json.Serialization;

namespace SimpleScan.Core.Models;

public enum ScanColorMode
{
    Color = 1,
    Grayscale = 2,
    BlackAndWhite = 4
}

/// <summary>Where the scanner takes paper from. The numbers match the WIA document handling values.</summary>
public enum DocumentSource
{
    Feeder = 1,
    Flatbed = 2
}

public class ScanSettings
{
    public string? SelectedDeviceId { get; set; }
    public int Dpi { get; set; } = 300;
    public ScanColorMode ColorMode { get; set; } = ScanColorMode.Color;
    public DocumentSource Source { get; set; } = DocumentSource.Flatbed;
    public bool EnableOcr { get; set; } = true;
    public string OcrLanguage { get; set; } = "en-US";
    public bool PromptSaveLocation { get; set; } = true;
    public string DefaultSaveDirectory { get; set; } = string.Empty;
    public string Theme { get; set; } = "system";

    public ScanSettings()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        DefaultSaveDirectory = Path.Combine(docs, "Scanned Documents");
    }
}
