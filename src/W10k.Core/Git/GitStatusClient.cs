using System.Diagnostics;
using System.Text;

namespace W10k.Git;

/// <summary>
/// How many staged/unstaged/conflicted/untracked entries gitstatusd may report.
/// gitstatusd's factory default is 1 for each (p10k's icon-only mode). The w10k
/// prompt shows real counts (S7), so these are raised; a count that reaches its
/// cap is rendered as "N+".
/// </summary>
public sealed record GitStatusLimits(int MaxStaged = 99, int MaxUnstaged = 99, int MaxConflicted = 99, int MaxUntracked = 99);

/// <summary>
/// Long-lived client for gitstatusd over stdio pipes (S6).
/// Requests are serialized; replies are matched by the opaque request id and
/// stale replies from a cancelled request are discarded.
/// </summary>
public sealed class GitStatusClient : IAsyncDisposable
{
    private readonly Process _proc;
    private readonly StreamWriter _toDaemon;
    private readonly StreamReader _fromDaemon;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly StringBuilder _buffer = new();
    private int _scan;
    private int _nextId;

    private GitStatusClient(Process proc)
    {
        _proc = proc;
        _toDaemon = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = false };
        _fromDaemon = new StreamReader(proc.StandardOutput.BaseStream, new UTF8Encoding(false));
    }

    public static GitStatusClient Start(string exePath, int numThreads = 1, GitStatusLimits? limits = null)
    {
        if (!File.Exists(exePath))
            throw new FileNotFoundException("gitstatusd not found. Run scripts/fetch-gitstatusd.ps1.", exePath);

        var psi = new ProcessStartInfo(exePath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string arg in BuildArgs(numThreads, limits))
            psi.ArgumentList.Add(arg);

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start gitstatusd.");
        DrainErrors(proc);
        return new GitStatusClient(proc);
    }

    /// <summary>
    /// Daemon arguments. Exposed for testing: the limits must be passed at spawn
    /// time, otherwise gitstatusd reports at most 1 for every dirty counter.
    /// </summary>
    public static string[] BuildArgs(int numThreads = 1, GitStatusLimits? limits = null)
    {
        var l = limits ?? new GitStatusLimits();
        return
        [
            "--num-threads", numThreads.ToString(),
            "--max-num-staged", l.MaxStaged.ToString(),
            "--max-num-unstaged", l.MaxUnstaged.ToString(),
            "--max-num-conflicted", l.MaxConflicted.ToString(),
            "--max-num-untracked", l.MaxUntracked.ToString(),
        ];
    }

    private static void DrainErrors(Process proc)
    {
        _ = Task.Run(async () =>
        {
            try { while (await proc.StandardError.ReadLineAsync().ConfigureAwait(false) is not null) { } }
            catch { /* daemon exited */ }
        });
    }

    public int ProcessId => _proc.Id;

    /// <summary>Handshake: send "}hello\x1f\x1e" and expect "}hello\x1f0\x1e".</summary>
    public async Task<bool> HandshakeAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _toDaemon.WriteAsync("}hello\u001f\u001e".AsMemory(), ct).ConfigureAwait(false);
            await _toDaemon.FlushAsync(ct).ConfigureAwait(false);
            string? record = await ReadRecordAsync(ct).ConfigureAwait(false);
            return record is not null && record.StartsWith("}hello\u001f0", StringComparison.Ordinal);
        }
        finally { _lock.Release(); }
    }

    public async Task<GitStatusResponse?> GetStatusAsync(string directory, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            int id = Interlocked.Increment(ref _nextId);
            string request = GitStatusProtocol.BuildRequest(id.ToString(), MsysPath.ToPosix(directory));
            await _toDaemon.WriteAsync(request.AsMemory(), ct).ConfigureAwait(false);
            await _toDaemon.FlushAsync(ct).ConfigureAwait(false);

            string myId = id.ToString();
            string? record;
            while ((record = await ReadRecordAsync(ct).ConfigureAwait(false)) is not null)
            {
                var response = GitStatusProtocol.Parse(record);
                if (response is null) continue;
                if (response.RequestId == myId) return response;
                // Stale reply (e.g. from a cancelled request): discard and keep waiting.
            }
            return null;
        }
        finally { _lock.Release(); }
    }

    private async Task<string?> ReadRecordAsync(CancellationToken ct)
    {
        char[] chunk = new char[1024];
        while (true)
        {
            for (; _scan < _buffer.Length; _scan++)
            {
                if (_buffer[_scan] == GitStatusProtocol.RecordSeparator)
                {
                    string record = _buffer.ToString(0, _scan);
                    _buffer.Remove(0, _scan + 1);
                    _scan = 0;
                    return record;
                }
            }
            int n = await _fromDaemon.ReadAsync(chunk.AsMemory(0, chunk.Length), ct).ConfigureAwait(false);
            if (n == 0) return null;
            _buffer.Append(chunk, 0, n);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            _toDaemon.Close();
        }
        catch { }
        try
        {
            if (!_proc.HasExited)
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
                try { await _proc.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
                catch { try { _proc.Kill(entireProcessTree: true); } catch { } }
            }
        }
        catch { }
        _lock.Dispose();
        _proc.Dispose();
    }
}