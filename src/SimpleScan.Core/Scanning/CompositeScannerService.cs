using SimpleScan.Core.Models;

namespace SimpleScan.Core.Scanning;

/// <summary>
/// Uses the native Windows scanner stack for every device it can see, and the WIA automation
/// interface only for the legacy devices it cannot. WIA stays for old USB scanners whose driver
/// never exposed itself to the modern broker.
/// </summary>
public sealed class CompositeScannerService : IScannerService, IDisposable
{
    private readonly WinRtScannerService _native = new();
    private readonly WiaScannerService _legacy = new();
    private readonly object _nativeIdsLock = new();
    private readonly HashSet<string> _nativeIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _discoveryGate = new(1, 1);
    private volatile bool _discovered;

    /// <summary>The stand-in device the screenshot job asks for, so the ready state can be photographed.</summary>
    private const string DemoScannerId = "demo-scanner";

    public event EventHandler? DevicesChanged;

    public CompositeScannerService()
    {
        _native.DevicesChanged += (_, _) =>
        {
            // A device appeared or left, so the ids have to be read again before the next scan.
            _discovered = false;
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public async Task<IReadOnlyList<ScannerDevice>> GetDevicesAsync()
    {
        var native = new List<ScannerDevice>();
        var legacy = new List<ScannerDevice>();

        try
        {
            var foundNative = await _native.GetDevicesAsync();
            native.AddRange(foundNative);
            lock (_nativeIdsLock)
            {
                _nativeIds.Clear();
                foreach (var device in foundNative)
                {
                    if (!string.IsNullOrWhiteSpace(device.Id)) _nativeIds.Add(device.Id);
                }
            }
        }
        catch
        {
            // No native stack: the WIA list below is the whole list.
        }

        try
        {
            legacy.AddRange(await _legacy.GetDevicesAsync());
        }
        catch
        {
            // A machine without WIA automation keeps the native list.
        }

        // The two stacks describe the same device with different ids, so the merge is by name.
        var devices = ScannerListMerge.Merge(native, legacy).ToList();

        // The UI screenshot job runs where there is no scanner. SIMPLESCAN_DEMO_SCANNER=<name> adds a
        // stand-in device so the window can be photographed with a scanner picked. It is not a scan
        // target: pressing Scan with it picked reaches no hardware and reports the failure.
        string demo = Environment.GetEnvironmentVariable("SIMPLESCAN_DEMO_SCANNER") ?? string.Empty;
        if (demo.Length > 0 && !devices.Any(d => string.Equals(d.Id, DemoScannerId, StringComparison.OrdinalIgnoreCase)))
        {
            devices.Add(new ScannerDevice(DemoScannerId, demo, "SimpleScan", "Stand-in device for screenshots"));
        }

        _discovered = true;
        return devices.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public Task<ScannerCapabilities> GetCapabilitiesAsync(string? deviceId)
        => IsNative(deviceId)
            ? _native.GetCapabilitiesAsync(deviceId)
            : Task.FromResult(ScannerCapabilities.Unknown);

    public Task<byte[]> ScanPageAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
        => IsNative(deviceId)
            ? _native.ScanPageAsync(deviceId, settings, progress, cancellationToken)
            : _legacy.ScanPageAsync(deviceId, settings, progress, cancellationToken);

    public async Task<IReadOnlyList<byte[]>> ScanPagesAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureDiscoveredAsync();
        return IsNative(deviceId)
            ? await _native.ScanPagesAsync(deviceId, settings, progress, cancellationToken)
            : await _legacy.ScanPagesAsync(deviceId, settings, progress, cancellationToken);
    }

    public async Task<byte[]?> ScanPreviewAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsNative(deviceId)) return null;
        return await _native.ScanPreviewAsync(deviceId, settings, progress, cancellationToken);
    }

    private bool IsNative(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        lock (_nativeIdsLock)
        {
            return _nativeIds.Contains(deviceId!);
        }
    }

    /// <summary>
    /// Makes sure the native id list is known. Without it a scan would be sent to WIA for a device
    /// that only the native stack can reach.
    /// </summary>
    private async Task EnsureDiscoveredAsync()
    {
        if (_discovered) return;

        await _discoveryGate.WaitAsync();
        try
        {
            if (_discovered) return;
            await GetDevicesAsync();
        }
        finally
        {
            _discoveryGate.Release();
        }
    }

    public void Dispose()
    {
        _native.Dispose();
        _discoveryGate.Dispose();
    }
}
