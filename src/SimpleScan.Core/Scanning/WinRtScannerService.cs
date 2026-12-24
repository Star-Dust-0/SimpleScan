using System.IO;
using SimpleScan.Core.Models;
using Windows.Devices.Enumeration;
using Windows.Devices.Scanners;
using Windows.Graphics.Printing;
using Windows.Storage;
using Windows.Storage.Streams;

namespace SimpleScan.Core.Scanning;

/// <summary>
/// The native Windows scanner stack (Windows.Devices.Scanners). It is the preferred engine: the
/// device reports its own capabilities, the scan can be cancelled, and preview is a device feature
/// instead of a guess. Devices it does not expose fall back to WIA in <see cref="CompositeScannerService"/>.
/// </summary>
public sealed class WinRtScannerService : IScannerService, IDisposable
{
    private DeviceWatcher? _watcher;
    private bool _disposed;

    public event EventHandler? DevicesChanged;

    public WinRtScannerService()
    {
        StartWatcher();
    }

    private void StartWatcher()
    {
        try
        {
            _watcher = DeviceInformation.CreateWatcher(DeviceClass.ImageScanner);
            _watcher.Added += (_, _) => DevicesChanged?.Invoke(this, EventArgs.Empty);
            _watcher.Removed += (_, _) => DevicesChanged?.Invoke(this, EventArgs.Empty);
            _watcher.Updated += (_, _) => DevicesChanged?.Invoke(this, EventArgs.Empty);
            _watcher.Start();
        }
        catch
        {
            // Without a watcher the list is simply refreshed by hand, as it was before.
            _watcher = null;
        }
    }

    public async Task<IReadOnlyList<ScannerDevice>> GetDevicesAsync()
    {
        var list = new List<ScannerDevice>();

        try
        {
            var found = await DeviceInformation.FindAllAsync(DeviceClass.ImageScanner);
            foreach (var device in found)
            {
                list.Add(new ScannerDevice(
                    device.Id,
                    string.IsNullOrWhiteSpace(device.Name) ? "Scanner" : device.Name,
                    string.Empty,
                    device.Name ?? string.Empty,
                    IsDefault: false));
            }
        }
        catch
        {
            // A machine with no scanner broker reports nothing rather than failing the refresh.
        }

        return list;
    }

    public async Task<ScannerCapabilities> GetCapabilitiesAsync(string? deviceId)
    {
        ImageScanner? scanner = await FromIdAsync(deviceId);
        if (scanner == null) return ScannerCapabilities.Unknown;

        bool flatbed = IsSourceSupported(scanner, ImageScannerScanSource.Flatbed);
        bool feeder = IsSourceSupported(scanner, ImageScannerScanSource.Feeder);
        bool auto = IsSourceSupported(scanner, ImageScannerScanSource.AutoConfigured);

        bool duplex = false;
        try
        {
            if (feeder) duplex = scanner.FeederConfiguration?.CanScanDuplex == true;
        }
        catch
        {
            duplex = false;
        }

        // Both sources are asked, not just the one picked right now: a scanner that can do 1200 DPI on
        // the glass and 300 through the feeder should offer 1200 while the flatbed is selected.
        var configurations = new List<IImageScannerSourceConfiguration>();
        try
        {
            if (flatbed && scanner.FlatbedConfiguration != null) configurations.Add(scanner.FlatbedConfiguration);
        }
        catch
        {
            // A source that cannot be read is simply not part of the union.
        }

        try
        {
            if (feeder && scanner.FeederConfiguration != null) configurations.Add(scanner.FeederConfiguration);
        }
        catch
        {
            // Same here.
        }

        var dpis = new List<int>();
        foreach (int candidate in new[] { 150, 200, 300, 600, 1200 })
        {
            foreach (var configuration in configurations)
            {
                try
                {
                    double min = Math.Max(75, Math.Min(configuration.MinResolution.DpiX, configuration.MinResolution.DpiY));
                    double max = Math.Min(1200, Math.Max(configuration.MaxResolution.DpiX, configuration.MaxResolution.DpiY));
                    if (candidate >= min && candidate <= max)
                    {
                        dpis.Add(candidate);
                        break;
                    }
                }
                catch
                {
                    // A driver that cannot report its range gets the standard list below.
                }
            }
        }

        if (dpis.Count == 0) dpis.AddRange(new[] { 150, 200, 300, 600 });

        var colorModes = new List<ScanColorMode>();
        foreach (var configuration in configurations)
        {
            try
            {
                if (!colorModes.Contains(ScanColorMode.Color) && configuration.IsColorModeSupported(ImageScannerColorMode.Color)) colorModes.Add(ScanColorMode.Color);
                if (!colorModes.Contains(ScanColorMode.Grayscale) && configuration.IsColorModeSupported(ImageScannerColorMode.Grayscale)) colorModes.Add(ScanColorMode.Grayscale);
                if (!colorModes.Contains(ScanColorMode.BlackAndWhite) && configuration.IsColorModeSupported(ImageScannerColorMode.Monochrome)) colorModes.Add(ScanColorMode.BlackAndWhite);
            }
            catch
            {
                // Fall through to the standard list.
            }
        }

        if (colorModes.Count == 0)
        {
            colorModes.AddRange(new[] { ScanColorMode.Color, ScanColorMode.Grayscale, ScanColorMode.BlackAndWhite });
        }

        return new ScannerCapabilities(
            SupportsFlatbed: flatbed || !feeder,
            SupportsFeeder: feeder,
            SupportsDuplex: duplex,
            SupportsAuto: auto,
            SupportedDpis: dpis,
            SupportedColorModes: colorModes,
            SupportsPreview: IsPreviewSupported(scanner, SourceFor(null)) || (feeder && IsPreviewSupported(scanner, ImageScannerScanSource.Feeder)));
    }

    public async Task<byte[]> ScanPageAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var pages = await ScanPagesAsync(deviceId, settings, progress, cancellationToken);
        if (pages.Count == 0)
        {
            throw new InvalidOperationException("The scanner finished without returning image data.");
        }

        return pages[0];
    }

    public async Task<IReadOnlyList<byte[]>> ScanPagesAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ImageScanner? scanner = await FromIdAsync(deviceId);
        if (scanner == null)
        {
            throw new FileNotFoundException("No connected scanner was found. Make sure the printer is turned on and connected by USB or Wi-Fi.");
        }

        var source = SourceFor(settings.Source);
        if (!IsSourceSupported(scanner, source))
        {
            throw new InvalidOperationException(settings.Source == DocumentSource.Feeder
                ? "This scanner does not offer a document feeder. Switch the document source to flatbed and scan again."
                : "This scanner does not offer a flatbed. Switch the document source to the feeder and scan again.");
        }

        ApplySettings(scanner, source, settings, progress);

        progress?.Report(settings.Source == DocumentSource.Feeder
            ? "Scanning from the document feeder... please wait."
            : "Scanning page... please wait.");

        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(Path.GetTempPath());
        var created = new List<StorageFile>();

        try
        {
            // The native call takes the token, so cancelling stops the hardware instead of leaving
            // the scanner running to the end of the sheet.
            ImageScannerScanResult result = await scanner.ScanFilesToFolderAsync(source, folder).AsTask(cancellationToken);

            var images = new List<byte[]>();
            foreach (var file in result.ScannedFiles)
            {
                created.Add(file);
                cancellationToken.ThrowIfCancellationRequested();

                progress?.Report($"Reading {file.Name}...");
                using var stream = await file.OpenStreamForReadAsync();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory, cancellationToken);
                images.Add(memory.ToArray());
            }

            if (images.Count == 0)
            {
                throw new InvalidOperationException("The scanner finished without returning image data.");
            }

            return images;
        }
        finally
        {
            foreach (var file in created)
            {
                try { await file.DeleteAsync(); } catch { }
            }
        }
    }

    public async Task<byte[]?> ScanPreviewAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ImageScanner? scanner = await FromIdAsync(deviceId);
        if (scanner == null) return null;

        var source = SourceFor(settings.Source);
        if (!IsSourceSupported(scanner, source) || !IsPreviewSupported(scanner, source)) return null;

        progress?.Report("Taking a preview...");

        using var stream = new InMemoryRandomAccessStream();
        await scanner.ScanPreviewToStreamAsync(source, stream).AsTask(cancellationToken);

        stream.Seek(0);
        var bytes = new byte[stream.Size];
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static async Task<ImageScanner?> FromIdAsync(string? deviceId)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                return await ImageScanner.FromIdAsync(deviceId);
            }

            var found = await DeviceInformation.FindAllAsync(DeviceClass.ImageScanner);
            if (found.Count == 0) return null;

            return await ImageScanner.FromIdAsync(found[0].Id);
        }
        catch
        {
            return null;
        }
    }

    private static ImageScannerScanSource SourceFor(DocumentSource? source) => source == DocumentSource.Feeder
        ? ImageScannerScanSource.Feeder
        : ImageScannerScanSource.Flatbed;

    private static bool IsSourceSupported(ImageScanner scanner, ImageScannerScanSource source)
    {
        try { return scanner.IsScanSourceSupported(source); }
        catch { return false; }
    }

    private static bool IsPreviewSupported(ImageScanner scanner, ImageScannerScanSource source)
    {
        try { return scanner.IsPreviewSupported(source); }
        catch { return false; }
    }

    /// <summary>Hands the chosen settings to the device before the scan starts.</summary>
    private static void ApplySettings(ImageScanner scanner, ImageScannerScanSource source, ScanSettings settings, IProgress<string>? progress)
    {
        try
        {
            var resolution = new ImageScannerResolution { DpiX = settings.Dpi, DpiY = settings.Dpi };

            if (source == ImageScannerScanSource.Feeder && scanner.FeederConfiguration is { } feeder)
            {
                feeder.Format = ImageScannerFormat.Png;
                feeder.DesiredResolution = resolution;
                feeder.ColorMode = ToColorMode(settings.ColorMode);

                bool wantsDuplex = settings.PageSides == ScanPageSides.TwoSided;
                if (wantsDuplex && feeder.CanScanDuplex != true)
                {
                    progress?.Report("This scanner cannot scan both sides. Scanning one side.");
                }
                else
                {
                    feeder.Duplex = wantsDuplex;
                }

                ApplyPageSize(settings.PageSize, feeder.IsPageSizeSupported, value => feeder.PageSize = value);
            }
            else if (scanner.FlatbedConfiguration is { } flatbed)
            {
                flatbed.Format = ImageScannerFormat.Png;
                flatbed.DesiredResolution = resolution;
                flatbed.ColorMode = ToColorMode(settings.ColorMode);
                // The flatbed has no page size of its own; the glass is the page.
            }
        }
        catch (Exception ex)
        {
            progress?.Report("This scanner did not accept every setting; it will use its own where it has to. " + ex.Message);
        }
    }

    private static void ApplyPageSize(ScanPageSize pageSize, Func<PrintMediaSize, PrintOrientation, bool> isSupported, Action<PrintMediaSize> apply)
    {
        PrintMediaSize? media = pageSize switch
        {
            ScanPageSize.A4 => PrintMediaSize.IsoA4,
            ScanPageSize.Letter => PrintMediaSize.NorthAmericaLetter,
            ScanPageSize.Legal => PrintMediaSize.NorthAmericaLegal,
            _ => null
        };

        if (media == null) return;

        try
        {
            if (isSupported(media.Value, PrintOrientation.Portrait))
            {
                apply(media.Value);
            }
        }
        catch
        {
            // A driver that cannot answer keeps its own page size.
        }
    }

    private static ImageScannerColorMode ToColorMode(ScanColorMode mode) => mode switch
    {
        ScanColorMode.Grayscale => ImageScannerColorMode.Grayscale,
        ScanColorMode.BlackAndWhite => ImageScannerColorMode.Monochrome,
        _ => ImageScannerColorMode.Color
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            if (_watcher != null && _watcher.Status == DeviceWatcherStatus.Started)
            {
                _watcher.Stop();
            }
        }
        catch
        {
            // Stopping a watcher that already stopped is not an error worth reporting.
        }

        _watcher = null;
    }
}
