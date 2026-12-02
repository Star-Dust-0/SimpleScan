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
    private const int WiaPropIdBrightness = 6154;
    private const int WiaPropIdContrast = 6155;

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

                        list.Add(new ScannerDevice(id, name, manufacturer, desc, isHp));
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

            // Order so that HP Smart Tank or preferred devices come first
            return (IReadOnlyList<ScannerDevice>)list
                .OrderByDescending(d => d.IsDefault)
                .ThenBy(d => d.Name)
                .ToList();
        });
    }

    public Task<byte[]> ScanPageAsync(
        string? deviceId,
        ScanSettings settings,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return RunInStaThread(() =>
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

                device = targetInfo.Connect();
                if (device == null || ((dynamic)device).Items.Count == 0)
                {
                    throw new InvalidOperationException("The device is connected but offers no scanning items.");
                }

                item = ((dynamic)device).Items[1];

                int appliedDpi = ApplyItemProperty(item.Properties, WiaPropIdHorizontalResolution, settings.Dpi);
                ApplyItemProperty(item.Properties, WiaPropIdVerticalResolution, appliedDpi);
                if (appliedDpi > 0 && appliedDpi != settings.Dpi)
                {
                    progress?.Report($"This scanner does not support {settings.Dpi} DPI. Scanning at {appliedDpi} DPI.");
                }

                int appliedIntent = ApplyItemProperty(item.Properties, WiaPropIdCurrentIntent, (int)settings.ColorMode);
                if (appliedIntent > 0 && appliedIntent != (int)settings.ColorMode)
                {
                    progress?.Report("This scanner does not support the requested color mode. Using the closest mode it offers.");
                }

                if (settings.Brightness != 0)
                {
                    ApplyItemProperty(item.Properties, WiaPropIdBrightness, settings.Brightness);
                }
                if (settings.Contrast != 0)
                {
                    ApplyItemProperty(item.Properties, WiaPropIdContrast, settings.Contrast);
                }

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report("Scanning page... please wait.");

                // The WIA transfer call itself cannot be interrupted; cancellation is checked
                // before it starts and by the caller while it runs.
                dynamic? imageFile;
                try
                {
                    imageFile = item.Transfer(WiaFormatBmp);
                }
                catch (COMException cx)
                {
                    try
                    {
                        imageFile = item.Transfer();
                    }
                    catch
                    {
                        throw InterpretComException(cx, devName);
                    }
                }

                if (imageFile == null)
                {
                    throw new InvalidOperationException("The scanner finished without returning image data.");
                }

                progress?.Report("Processing the scanned image...");
                return ExtractBytesFromImageFile(imageFile);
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
        string tempFile = Path.Combine(Path.GetTempPath(), $"simplescan_{Guid.NewGuid():N}.tmp");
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

        return value;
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
        uint hr = (uint)cx.ErrorCode;
        return hr switch
        {
            0x80210006 => new InvalidOperationException($"The scanner '{scannerName}' is busy with another job. Try again in a few seconds."),
            0x80210003 => new InvalidOperationException($"The scanner '{scannerName}' is not responding or is turned off. Check the connection."),
            0x80210001 => new InvalidOperationException($"The driver for '{scannerName}' reported an error."),
            0x80210005 => new InvalidOperationException($"The scanner lid is open or the feeder is out of paper."),
            0x80210007 => new OperationCanceledException("The scan was cancelled."),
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
