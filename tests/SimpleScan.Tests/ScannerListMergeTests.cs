using SimpleScan.Core.Models;
using SimpleScan.Core.Scanning;

namespace SimpleScan.Tests;

/// <summary>
/// The native and legacy stacks name one scanner in two different id formats, which is why the same
/// device used to be listed twice. These tests pin the merge that decides it.
/// </summary>
public class ScannerListMergeTests
{
    private static ScannerDevice Native(string id, string name) => new(id, name, "HP", "Flatbed scanner");

    private static ScannerDevice Wia(string id, string name) => new(id, name, "HP", "Flatbed scanner");

    [Fact]
    public void Merge_KeepsOneEntry_WhenTheStacksNameTheSameScanner()
    {
        var native = new[] { Native(@"\\?\SWD#WSDSCAN#hp4103#{6bdd1fc6-810f-11d0-bec7-08002be2092f}", "HP LaserJet Pro MFP 4103") };
        var legacy = new[] { Wia(@"{6BDD1FC6-810F-11D0-BEC7-08002BE2092F}\0001", "HP LaserJet Pro MFP 4103") };

        var merged = ScannerListMerge.Merge(native, legacy);

        var only = Assert.Single(merged);
        Assert.Equal(native[0].Id, only.Id);
    }

    [Fact]
    public void Merge_IgnoresCaseAndExtraSpaces_WhenComparingNames()
    {
        var native = new[] { Native("native-1", "HP LaserJet Pro MFP 4103") };
        var legacy = new[] { Wia("wia-1", "  hp   laserjet pro mfp 4103 ") };

        Assert.Single(ScannerListMerge.Merge(native, legacy));
    }

    [Fact]
    public void Merge_KeepsBothEntries_WhenTheNamesDiffer()
    {
        var native = new[] { Native("native-1", "HP LaserJet Pro MFP 4103") };
        var legacy = new[] { Wia("wia-1", "Canon LiDE 300") };

        var merged = ScannerListMerge.Merge(native, legacy);

        Assert.Equal(2, merged.Count);
        Assert.Equal("Canon LiDE 300", merged[0].Name);
        Assert.Equal("HP LaserJet Pro MFP 4103", merged[1].Name);
    }

    [Fact]
    public void Merge_DropsLegacyDuplicatesOfTheSameId()
    {
        var legacy = new[] { Wia("wia-1", "Scanner A"), Wia("wia-1", "Scanner A") };

        Assert.Single(ScannerListMerge.Merge(Array.Empty<ScannerDevice>(), legacy));
    }

    [Fact]
    public void Merge_ReturnsTheLegacyList_WhenTheNativeStackFoundNothing()
    {
        var legacy = new[] { Wia("wia-1", "Scanner A"), Wia("wia-2", "Scanner B") };

        Assert.Equal(2, ScannerListMerge.Merge(Array.Empty<ScannerDevice>(), legacy).Count);
    }
}
