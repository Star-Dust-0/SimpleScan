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

/// <summary>What is being scanned. It only picks sensible defaults; every field stays editable.</summary>
public enum ScanItemType
{
    Document,
    Text,
    Photo
}

/// <summary>One side or both. Two-sided needs the document feeder. The number is the WIA duplex bit.</summary>
public enum ScanPageSides
{
    OneSided = 0,
    TwoSided = 4
}

/// <summary>Paper size handed to the driver. The numbers are the WIA page size values.</summary>
public enum ScanPageSize
{
    Auto = 0,
    A4 = 1,
    Letter = 2,
    Legal = 3
}

/// <summary>Which way the exported page is turned. Only used with a fixed output page size.</summary>
public enum ScanOrientation
{
    Portrait,
    Landscape
}

public class ScanSettings
{
    public string? SelectedDeviceId { get; set; }
    public int Dpi { get; set; } = 300;
    public ScanColorMode ColorMode { get; set; } = ScanColorMode.Color;
    public DocumentSource Source { get; set; } = DocumentSource.Flatbed;
    public ScanItemType ItemType { get; set; } = ScanItemType.Document;
    public ScanPageSides PageSides { get; set; } = ScanPageSides.OneSided;
    public ScanPageSize PageSize { get; set; } = ScanPageSize.A4;
    public bool AutoOrient { get; set; } = true;
    public ScanPageSize OutputPageSize { get; set; } = ScanPageSize.Auto;
    public ScanOrientation OutputOrientation { get; set; } = ScanOrientation.Portrait;
    public bool EnableOcr { get; set; } = true;
    public string OcrLanguage { get; set; } = "en-US";
    public bool PromptSaveLocation { get; set; } = true;
    public string DefaultSaveDirectory { get; set; } = string.Empty;
    public string Theme { get; set; } = "system";

    /// <summary>Interface language: "ar" or "en".</summary>
    public string Language { get; set; } = "en";

    /// <summary>Default image format for Save as images: "jpg" or "png".</summary>
    public string ImageFormat { get; set; } = "jpg";

    /// <summary>JPEG quality, 1-100. Higher keeps more detail and makes bigger files.</summary>
    public int JpegQuality { get; set; } = 90;

    /// <summary>How the pages are shown: "single", "grid", "booklet" or "fit".</summary>
    public string PreviewViewMode { get; set; } = "single";

    /// <summary>Check for a newer release shortly after launch and every six hours.</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>Window material: "mica", "micaalt" or "acrylic".</summary>
    public string Backdrop { get; set; } = "micaalt";

    /// <summary>The scanner that opens with the app, when it is connected.</summary>
    public string? DefaultScannerId { get; set; }

    /// <summary>Which scanners are offered, and in what order.</summary>
    public List<ScannerPreference> ScannerPreferences { get; set; } = new();

    public ScanSettings()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        DefaultSaveDirectory = Path.Combine(docs, "Scanned Documents");
    }
}
