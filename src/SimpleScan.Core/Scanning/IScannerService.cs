using SimpleScan.Core.Models;

namespace SimpleScan.Core.Scanning;

/// <summary>What one scanner can actually do, asked of the device instead of assumed.</summary>
public sealed record ScannerCapabilities(
    bool SupportsFlatbed,
    bool SupportsFeeder,
    bool SupportsDuplex,
    bool SupportsAuto,
    IReadOnlyList<int> SupportedDpis,
    IReadOnlyList<ScanColorMode> SupportedColorModes,
    bool SupportsPreview)
{
    /// <summary>What a driver that reports nothing is treated as: a plain one-page flatbed.</summary>
    public static ScannerCapabilities Unknown { get; } = new(
        SupportsFlatbed: true,
        SupportsFeeder: false,
        SupportsDuplex: false,
        SupportsAuto: false,
        SupportedDpis: new[] { 150, 200, 300, 600 },
        SupportedColorModes: new[] { ScanColorMode.Color, ScanColorMode.Grayscale, ScanColorMode.BlackAndWhite },
        SupportsPreview: false);
}

public interface IScannerService
{
    /// <summary>Raised when a scanner is plugged in, removed or changes, so the list stays live.</summary>
    event EventHandler? DevicesChanged;

    Task<IReadOnlyList<ScannerDevice>> GetDevicesAsync();

    /// <summary>
    /// What the device reports it can do. A driver that cannot answer gets
    /// <see cref="ScannerCapabilities.Unknown"/> rather than invented capabilities.
    /// </summary>
    Task<ScannerCapabilities> GetCapabilitiesAsync(string? deviceId)
        => Task.FromResult(ScannerCapabilities.Unknown);

    Task<byte[]> ScanPageAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Scans from the configured source. A flatbed returns one image; a document feeder returns
    /// one image per sheet it pulls through.
    /// </summary>
    Task<IReadOnlyList<byte[]>> ScanPagesAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A quick low-resolution pass, when the scanner offers one. Null means this scanner or this
    /// driver cannot preview.
    /// </summary>
    Task<byte[]?> ScanPreviewAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult<byte[]?>(null);
}
