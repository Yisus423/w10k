using W10k;
using W10k.Git;
using Xunit;

namespace W10k.Core.Tests;

// S3/T12: persist last-known status so a fresh shell's first prompt shows git instantly.
public class StatusCacheStoreTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "w10k-cache-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void SaveAndLoad_RoundTripsResponseAndRoot()
    {
        string path = TempPath();
        try
        {
            var store = new StatusCacheStore(path);
            store.Save(new[]
            {
                new StatusCacheStore.Entry
                {
                    Dir = @"C:\repo",
                    Root = @"C:\repo",
                    SavedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    Response = new GitStatusResponse { HasRepo = true, LocalBranch = "main", NumUntracked = 3 },
                },
            });

            var loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("main", loaded[0].Response.LocalBranch);
            Assert.Equal(3, loaded[0].Response.NumUntracked);
            Assert.Equal(@"C:\repo", loaded[0].Root);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Load_MissingFile_ReturnsEmpty()
        => Assert.Empty(new StatusCacheStore(TempPath()).Load());

    [Fact]
    public void Load_DropsEntriesOlderThan30Days()
    {
        string path = TempPath();
        try
        {
            var store = new StatusCacheStore(path);
            store.Save(new[]
            {
                new StatusCacheStore.Entry
                {
                    Dir = @"C:\old",
                    SavedAtUnix = DateTimeOffset.UtcNow.AddDays(-40).ToUnixTimeSeconds(),
                    Response = new GitStatusResponse { HasRepo = true, LocalBranch = "dead" },
                },
            });
            Assert.Empty(store.Load());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}