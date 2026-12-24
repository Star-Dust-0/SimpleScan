using SimpleScan.Core.Models;

namespace SimpleScan.Core.Scanning;

/// <summary>
/// The native stack (Windows.Devices.Scanners) and the legacy one (WIA) name the same physical
/// scanner differently: a PnP device path against a WIA GUID. The ids therefore never match, and the
/// same scanner used to appear twice in the picker. The name is what the two stacks share, so it is
/// what decides; a device the native stack found wins over its legacy entry.
/// </summary>
public static class ScannerListMerge
{
    /// <summary>The native list first, then the legacy entries the native list did not already cover.</summary>
    public static IReadOnlyList<ScannerDevice> Merge(
        IEnumerable<ScannerDevice> native,
        IEnumerable<ScannerDevice> legacy)
    {
        var merged = new List<ScannerDevice>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var device in native)
        {
            if (string.IsNullOrWhiteSpace(device.Id) || !ids.Add(device.Id)) continue;
            merged.Add(device);

            string name = NormalizeName(device.Name);
            if (name.Length > 0) names.Add(name);
        }

        foreach (var device in legacy)
        {
            if (string.IsNullOrWhiteSpace(device.Id) || ids.Contains(device.Id)) continue;

            string name = NormalizeName(device.Name);
            if (name.Length > 0 && names.Contains(name)) continue;

            merged.Add(device);
            ids.Add(device.Id);
            if (name.Length > 0) names.Add(name);
        }

        return merged.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A device name reduced to what two stacks can be compared on: case and spacing dropped.</summary>
    public static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;

        var builder = new System.Text.StringBuilder(name.Length);
        bool lastWasSpace = false;
        foreach (char c in name.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (lastWasSpace) continue;
                lastWasSpace = true;
                builder.Append(' ');
                continue;
            }

            lastWasSpace = false;
            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
