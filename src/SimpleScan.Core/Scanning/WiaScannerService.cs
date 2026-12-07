using System.IO;
using System.Runtime.InteropServices;
using SimpleScan.Core.Models;

#pragma warning disable CS8600, CS8602, CS8604
namespace SimpleScan.Core.Scanning;

public class WiaScannerService : IScannerService
{
    private const string WiaFormatBmp = "{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}";
    private const string WiaFormatPng = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";
    private const string WiaFormatJpg = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";

    // WIA Device Info Property IDs
    private const int WiaDevPropIdManufacturer = 3;
    private const int WiaDevPropIdDescription = 4;
    private const int WiaDevPropIdType = 5;
    private const int WiaDevPropIdName = 7;

    // WIA Item Property IDs
    private const int WiaPropIdCurrentIntent = 6146;
    private const int WiaPropIdHorizontalResolution = 6147;
    private const int WiaPropIdVerticalResolution = 6148;
    private const int WiaPropIdHorizontalExtent = 6151;
    private const int WiaPropIdVerticalExtent = 6152;
    private const int WiaPropIdDocumentHandlingCapabilities = 3086;
    private const int WiaPropIdDocumentHandlingStatus = 3087;
    private const int WiaPropIdDocumentHandlingSelect = 3088;
    private const int WiaPropIdPageSize = 3097;

    public Task<IReadOnlyList<ScannerDevice>> GetDevicesAsync()
    {
        return RunInStaThread(() =>
        {
            var list = new List<ScannerDevice>();
            Type? devMgrType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (devMgrType == null)
            {
                return (IReadOnlyList<ScannerDevice>)list;
            }

            dynamic? manager = Activator.CreateInstance(devMgrType);
            if (manager == null) return list;

            dynamic? deviceInfos = null;
            try
            {
                deviceInfos = manager.DeviceInfos;
                int count = deviceInfos.Count;

                for (int i = 1; i <= count; i++)
                {
                    try
                    {
                        dynamic info = deviceInfos[i];
                        string id = Convert.ToString(info.DeviceID) ?? string.Empty;

                        if (!IsScannerInfo(info))
                        {
                            continue;
                        }

                        string name = GetDevicePropertyById(info.Properties, WiaDevPropIdName, "WIA scanner");
                        string desc = GetDevicePropertyById(info.Properties, WiaDevPropIdDescription, name);
                        string manufacturer = GetDevicePropertyById(info.Properties, WiaDevPropIdManufacturer, "Generic");

                        bool isHp = name.Contains("HP", StringComparison.OrdinalIgnoreCase) ||
                                    desc.Contains("HP", StringComparison.OrdinalIgnoreCase) ||
                                    id.Contains("HP", StringComparison.OrdinalIgnoreCase);

                        list.Add(new ScannerDevice(id, name, manufacturer, desc, IsDefault: isHp));
                    }
                    catch
                    {
                        // Ignore devices that fail enumeration
                    }
                }
            }
            finally
            {
                ReleaseComObject(deviceInfos);
                ReleaseComObject(manager);
            }

            // Preferred (HP) devices first, then alphabetical.
            return (IReadOnlyList<ScannerDevice>)list
                .OrderByDescending(d => d.IsDefault)
                .ThenBy(d => d.Name)
                .ToList();
        });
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

    public Task<IReadOnlyList<byte[]>> ScanPagesAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return RunInStaThread<IReadOnlyList<byte[]>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report("Connecting to the scanner...");

            Type? devMgrType = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (devMgrType == null)
            {
                throw new InvalidOperationException("The WIA subsystem is not available on this Windows PC.");
            }

            dynamic? manager = Activator.CreateInstance(devMgrType);
            if (manager == null)
            {
                throw new InvalidOperationException("The WIA device manager could not be started.");
            }

            dynamic? device = null;
            dynamic? deviceInfos = null;
            dynamic? targetInfo = null;
            dynamic? item = null;
            var candidates = new List<dynamic>();

            try
            {
                deviceInfos = manager.DeviceInfos;
                int infoCount = deviceInfos.Count;

                for (int i = 1; i <= infoCount; i++)
                {
                    dynamic info = deviceInfos[i];
                    bool isScanner;
                    try { isScanner = IsScannerInfo(info); } catch { isScanner = false; }
                    if (!isScanner) continue;

                    candidates.Add(info);

                    if (targetInfo == null && !string.IsNullOrEmpty(deviceId) &&
                        string.Equals(Convert.ToString(info.DeviceID), deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        targetInfo = info;
                    }
                }

                // Fall back to the first real scanner, never to an arbitrary device entry.
                targetInfo ??= candidates.Count > 0 ? candidates[0] : null;

                if (targetInfo == null)
                {
                    throw new FileNotFoundException("No connected scanner was found. Make sure the printer is turned on and connected by USB or Wi-Fi.");
                }

                string devName = GetDevicePropertyById(targetInfo.Properties, WiaDevPropIdName, "Scanner");
                progress?.Report($"Connected to {devName}. Setting resolution ({settings.Dpi} DPI)...");

                try
                {
                    device = targetInfo.Connect();
                }
                catch (COMException connectEx)
                {
                    throw InterpretComException(connectEx, devName);
                }
                if (device == null || ((dynamic)device).Items.Count == 0)
                {
                    throw new InvalidOperationException("The device is connected but offers no scanning items.");
                }

                item = ((dynamic)device).Items[1];

                int appliedDpi = ApplyItemProperty(item.Properties, WiaPropIdHorizontalResolution, settings.Dpi);
                ApplyItemProperty(item.Properties, WiaPropIdVerticalResolution, appliedDpi > 0 ? appliedDpi : settings.Dpi);

                if (appliedDpi <= 0)
                {
                    progress?.Report($"This scanner does not report its resolution. The scan may not be at {settings.Dpi} DPI.");
                }
                else if (appliedDpi != settings.Dpi)
                {
                    progress?.Report($"This scanner does not support {settings.Dpi} DPI. Scanning at {appliedDpi} DPI.");
                }

                int appliedIntent = ApplyItemProperty(item.Properties, WiaPropIdCurrentIntent, (int)settings.ColorMode);
                if (appliedIntent <= 0)
                {
                    progress?.Report("This scanner does not report its color mode. The scan may not use the mode you chose.");
                }
                else if (appliedIntent != (int)settings.ColorMode)
                {
                    progress?.Report("This scanner does not support the requested color mode. Using the closest mode it offers.");
                }

                bool fromFeeder = settings.Source == DocumentSource.Feeder;
                bool twoSided = settings.PageSides == ScanPageSides.TwoSided;

                if (twoSided && !fromFeeder)
                {
                    progress?.Report("Two-sided scanning needs the document feeder. Scanning one side from the flatbed.");
                    twoSided = false;
                }

                if (fromFeeder)
                {
                    progress?.Report("Preparing the document feeder...");

                    int feederCapabilities = ReadItemProperty(item.Properties, WiaPropIdDocumentHandlingCapabilities);
                    bool feederReported = (feederCapabilities & 1) != 0;

                    int requestedHandling = 1 | (twoSided ? (int)ScanPageSides.TwoSided : 0);
                    int appliedSource = ApplyItemProperty(item.Properties, WiaPropIdDocumentHandlingSelect, requestedHandling);
                    if (appliedSource > 0 && twoSided && (appliedSource & (int)ScanPageSides.TwoSided) == 0)
                    {
                        progress?.Report("This scanner cannot scan both sides. Scanning one side.");
                        twoSided = false;
                    }

                    if (appliedSource <= 0)
                    {
                        throw new InvalidOperationException(
                            feederReported
                                ? "The document feeder could not be selected. Check that paper is loaded and the cover is closed, or switch the document source to flatbed."
                                : "This scanner does not offer a document feeder. Switch the document source to flatbed and scan again.");
                    }

                    int feederStatus = ReadItemProperty(item.Properties, WiaPropIdDocumentHandlingStatus);
                    if ((feederStatus & 1) != 0)
                    {
                        throw new InvalidOperationException("The document feeder reports a paper jam. Clear the feeder and try again.");
                    }
                }

                if (settings.PageSize != ScanPageSize.Auto)
                {
                    int requestedPageSize = (int)settings.PageSize;
                    int appliedPageSize = ApplyItemProperty(item.Properties, WiaPropIdPageSize, requestedPageSize);
                    if (appliedPageSize <= 0)
                    {
                        progress?.Report("This scanner does not report a paper size. It will use its own default.");
                    }
                    else if (appliedPageSize != requestedPageSize)
                    {
                        progress?.Report("This scanner does not offer the chosen paper size. It will use its own default.");
                    }
                }

                var pageImages = new List<byte[]>();
                int maxPages = fromFeeder ? 100 : 1;

                for (int pageNumber = 1; pageNumber <= maxPages; pageNumber++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(fromFeeder
                        ? $"Scanning page {pageNumber} from the feeder... please wait."
                        : "Scanning page... please wait.");

                    // The WIA transfer call itself cannot be interrupted; cancellation is checked
                    // before each sheet and by the caller while it runs.
                    dynamic? imageFile = null;
                    try
                    {
                        // One transfer per sheet. Retrying a failed transfer would pull a second
                        // page from a flatbed and hide the real error behind the first one.
                        imageFile = item.Transfer(WiaFormatBmp);
                    }
                    catch (COMException cx)
                    {
                        if (fromFeeder && pageImages.Count > 0)
                        {
                            // A feeder reports the end of the stack as a transfer error.
                            break;
                        }

                        throw InterpretComException(cx, devName);
                    }
                    catch (Exception) when (fromFeeder && pageImages.Count > 0)
                    {
                        // A feeder reports the end of the stack as a transfer error; the pages
                        // already pulled are good.
                        break;
                    }

                    if (imageFile == null)
                    {
                        if (fromFeeder && pageImages.Count > 0) break;
                        throw new InvalidOperationException("The scanner finished without returning image data.");
                    }

                    progress?.Report(fromFeeder
                        ? $"Processing page {pageNumber}..."
                        : "Processing the scanned image...");
                    pageImages.Add(ExtractBytesFromImageFile(imageFile));

                    if (!fromFeeder) break;
                }

                if (pageImages.Count == 0)
                {
                    throw new InvalidOperationException(fromFeeder
                        ? "The document feeder did not return a page. Check that paper is loaded."
                        : "The scanner finished without returning image data.");
                }

                return (IReadOnlyList<byte[]>)pageImages;
            }
            finally
            {
                ReleaseComObject(item);
                foreach (var candidate in candidates)
                {
                    ReleaseComObject(candidate);
                }
                ReleaseComObject(deviceInfos);
                ReleaseComObject(device);
                ReleaseComObject(manager);
            }
        });
    }

    private static byte[] ExtractBytesFromImageFile(dynamic imageFile)
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"simplescan_{Guid.NewGuid():N}.bmp");
        try
        {
            imageFile.SaveFile(tempFile);
            return File.ReadAllBytes(tempFile);
        }
        catch
        {
            try
            {
                dynamic fileData = imageFile.FileData;
                return (byte[])fileData.BinaryData;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Could not read the scanned image data: " + ex.Message, ex);
            }
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { }
            }
            try { Marshal.ReleaseComObject(imageFile); } catch { }
        }
    }

    /// <summary>Reads a scanner property, or -1 when the driver does not expose it.</summary>
    private static int ReadItemProperty(dynamic properties, int propertyId)
    {
        try
        {
            foreach (dynamic prop in properties)
            {
                if (prop.PropertyID != propertyId) continue;
                try { return Convert.ToInt32(prop.Value); } catch { return -1; }
            }
        }
        catch
        {
            // A driver that cannot enumerate its properties reports nothing.
        }

        return -1;
    }

    /// <summary>
    /// Sets a scanner property and returns the value the driver reports afterwards, or -1 when
    /// the driver does not expose the property at all.
    /// </summary>
    private static int ApplyItemProperty(dynamic properties, int propertyId, int value)
    {
        try
        {
            foreach (dynamic prop in properties)
            {
                if (prop.PropertyID != propertyId) continue;

                try { prop.Value = value; } catch { }

                try { return Convert.ToInt32(prop.Value); } catch { return value; }
            }
        }
        catch
        {
            // A driver that cannot report the property is left at whatever it accepted.
        }

        return -1;
    }

    private static bool IsScannerInfo(dynamic info)
    {
        int type = 0;
        try { type = Convert.ToInt32(info.Type); } catch { }

        string id = Convert.ToString(info.DeviceID) ?? string.Empty;

        // WiaDeviceType.ScannerDeviceType is 1 (65537 in raw STI properties).
        return type == 1 || type == 65537 ||
               id.Contains("Scan", StringComparison.OrdinalIgnoreCase) ||
               id.Contains("Escl", StringComparison.OrdinalIgnoreCase);
    }

    private static void ReleaseComObject(object? comObject)
    {
        if (comObject == null) return;
        try
        {
            if (Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }
        catch
        {
            // Releasing is best effort; a double release or a released object must not fail a scan.
        }
    }

    private static string GetDevicePropertyById(dynamic properties, int propertyId, string defaultValue)
    {
        try
        {
            foreach (dynamic prop in properties)
            {
                if (prop.PropertyID == propertyId)
                {
                    return Convert.ToString(prop.Value) ?? defaultValue;
                }
            }
        }
        catch { }
        return defaultValue;
    }

    private static Exception InterpretComException(COMException cx, string scannerName)
    {
        // WIA error codes, as documented for IWiaItem2::Transfer and IWiaItem::Transfer.
        uint hr = (uint)cx.ErrorCode;
        return hr switch
        {
            0x80210001 => new InvalidOperationException($"The driver for '{scannerName}' reported a general failure. Try reconnecting the scanner."),
            0x80210002 => new InvalidOperationException($"The scanner '{scannerName}' is busy with another job. Try again in a few seconds."),
            0x80210003 => new InvalidOperationException($"The scanner '{scannerName}' reports no paper. Load a page on the glass or in the feeder."),
            0x80210004 => new InvalidOperationException($"The scanner '{scannerName}' is warming up. Wait a few seconds and scan again."),
            0x80210005 => new InvalidOperationException($"The scanner '{scannerName}' is offline. Check that it is switched on and connected."),
            0x80210006 => new InvalidOperationException($"The scanner '{scannerName}' is busy with another job. Try again in a few seconds."),
            0x80210007 => new InvalidOperationException($"The scanner '{scannerName}' is still warming up. Wait a few seconds and scan again."),
            0x80210008 => new InvalidOperationException($"The scanner '{scannerName}' reported a paper jam. Clear it and try again."),
            0x80210009 => new InvalidOperationException($"The scanner '{scannerName}' reports that its cover is open. Close it and try again."),
            0x8021000A => new InvalidOperationException($"The scanner '{scannerName}' is out of memory for this scan. Try a lower resolution."),
            0x8021000B => new InvalidOperationException($"The scanner '{scannerName}' cannot reach its network location."),
            0x8021000C => new InvalidOperationException($"The scanner '{scannerName}' is not accepting jobs right now."),
            0x8021000D => new InvalidOperationException($"The scanner '{scannerName}' reports a problem with its lamp or sensor."),
            0x8021000E => new InvalidOperationException($"The scanner '{scannerName}' cannot scan while it is in use by another program."),
            _ => new InvalidOperationException($"Scanner communication error (0x{hr:X8}): {cx.Message}", cx)
        };
    }

    private static Task<T> RunInStaThread<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
