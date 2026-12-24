using SimpleScan.Core.Storage;

namespace SimpleScan.Tests;

public class ScanSessionStoreTests
{
    private static string NewRoot() => Path.Combine(Path.GetTempPath(), $"ss_{Guid.NewGuid():N}");

    [Fact]
    public async Task SavePage_WritesTheFileIntoTheSessionFolder()
    {
        string root = NewRoot();
        try
        {
            using var store = new ScanSessionStore(root);
            string path = await store.SavePageAsync(new byte[] { 1, 2, 3, 4 }, 1);

            Assert.True(File.Exists(path));
            Assert.StartsWith(Path.GetFullPath(store.SessionFolder), Path.GetFullPath(path));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, await File.ReadAllBytesAsync(path));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task DeletePage_RemovesOnlyThatPage()
    {
        string root = NewRoot();
        try
        {
            using var store = new ScanSessionStore(root);
            string first = await store.SavePageAsync(new byte[] { 1 }, 1);
            string second = await store.SavePageAsync(new byte[] { 2 }, 2);

            store.DeletePage(first);

            Assert.False(File.Exists(first));
            Assert.True(File.Exists(second));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task DeletePage_IgnoresFilesOutsideTheSession()
    {
        string root = NewRoot();
        string outside = Path.Combine(Path.GetTempPath(), $"outside_{Guid.NewGuid():N}.png");
        try
        {
            await File.WriteAllBytesAsync(outside, new byte[] { 9 });
            using var store = new ScanSessionStore(root);

            store.DeletePage(outside);

            Assert.True(File.Exists(outside));
        }
        finally
        {
            if (File.Exists(outside)) File.Delete(outside);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Dispose_RemovesTheSessionFolder()
    {
        string root = NewRoot();
        string folder;
        try
        {
            var store = new ScanSessionStore(root);
            folder = store.SessionFolder;
            await store.SavePageAsync(new byte[] { 1, 2 }, 1);

            store.Dispose();

            Assert.False(Directory.Exists(folder));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void CleanOrphans_RemovesOldSessionsAndKeepsYoungOnes()
    {
        string root = NewRoot();
        try
        {
            Directory.CreateDirectory(root);
            string oldFolder = Path.Combine(root, "session_old");
            string youngFolder = Path.Combine(root, "session_young");
            Directory.CreateDirectory(oldFolder);
            Directory.CreateDirectory(youngFolder);

            Directory.SetLastWriteTimeUtc(oldFolder, DateTime.UtcNow - TimeSpan.FromHours(48));
            Directory.SetLastWriteTimeUtc(youngFolder, DateTime.UtcNow - TimeSpan.FromHours(1));

            using var store = new ScanSessionStore(root);
            int removed = store.CleanOrphans();

            Assert.Equal(1, removed);
            Assert.False(Directory.Exists(oldFolder));
            Assert.True(Directory.Exists(youngFolder));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
