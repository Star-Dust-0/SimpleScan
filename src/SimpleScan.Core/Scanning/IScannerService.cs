using SimpleScan.Core.Models;

namespace SimpleScan.Core.Scanning;

public interface IScannerService
{
    Task<IReadOnlyList<ScannerDevice>> GetDevicesAsync();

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
}
