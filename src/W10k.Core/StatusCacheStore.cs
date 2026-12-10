using System.Text.Json;
using W10k.Git;

namespace W10k;

/// <summary>
/// Persists the last-known git status per directory (S3/T12) so the first prompt of a
/// fresh shell can render git instantly, before gitstatusd has opened any repository.
/// Best-effort: any I/O failure leaves the engine working from memory.
/// </summary>
public sealed class StatusCacheStore
{
    public const int Version = 1;
    public const int MaxEntries = 64;
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    public sealed class Entry
    {
        public string Dir { get; set; } = "";
        public string Root { get; set; } = "";
        public long SavedAtUnix { get; set; }
        public GitStatusResponse Response { get; set; } = new();
    }

    public sealed class FileModel
    {
        public int Version { get; set; }
        public List<Entry> Entries { get; set; } = new();
    }

    private readonly string _path;

    public StatusCacheStore(string? path = null) => _path = path ?? DefaultPath();

    public static string DefaultPath()
    {
        string? env = Environment.GetEnvironmentVariable("W10K_CACHE_PATH");
        if (!string.IsNullOrEmpty(env)) return env;
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "w10k", "status-cache.json");
    }

    public IReadOnlyList<Entry> Load()
    {
        try
        {
            if (!File.Exists(_path)) return Array.Empty<Entry>();
            var model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(_path));
            if (model is null || model.Version != Version || model.Entries is null)
                return Array.Empty<Entry>();

            long cutoff = DateTimeOffset.UtcNow.Subtract(MaxAge).ToUnixTimeSeconds();
            return model.Entries
                .Where(e => !string.IsNullOrEmpty(e.Dir) && e.SavedAtUnix >= cutoff)
                .Take(MaxEntries)
                .ToList();
        }
        catch { return Array.Empty<Entry>(); }
    }

    public void Save(IReadOnlyList<Entry> entries)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var model = new FileModel { Version = Version, Entries = entries.Take(MaxEntries).ToList() };
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(model));
            File.Move(tmp, _path, overwrite: true);
        }
        catch { /* best effort */ }
    }
}