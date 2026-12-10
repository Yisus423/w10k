using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using W10k;
using W10k.Git;
using W10k.Segments;

BenchmarkSwitcher.FromAssembly(typeof(RenderBenchmarks).Assembly).Run(args);

/// <summary>
/// S10: render latency and allocations for the parts that run on every prompt.
/// External tools (Oh My Posh / Starship) are compared by scripts/bench-compare.ps1,
/// because they are separate processes and not in-process code.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class RenderBenchmarks
{
    private Engine _lean = null!;
    private Engine _rainbow = null!;
    private PromptContext _ctx = null!;

    [GlobalSetup]
    public void Setup()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-bench-cache.json");
        _lean = new Engine("bench-root", store: new StatusCacheStore(cache),
            config: new W10kConfig { Preset = PromptPreset.Lean });
        _rainbow = new Engine("bench-root", store: new StatusCacheStore(cache),
            config: new W10kConfig { Preset = PromptPreset.Rainbow, Separator = PromptSeparator.Ascii });
        _ctx = new PromptContext
        {
            Cwd = @"C:\Users\dev\projects\w10k\src\W10k.Core",
            Success = true,
            DurationMs = 3200,
            Git = new GitStatusResponse
            {
                HasRepo = true,
                LocalBranch = "main",
                Ahead = 1,
                NumStaged = 2,
                NumUnstaged = 3,
                NumUntracked = 4,
            },
        };
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _lean.Dispose();
        _rainbow.Dispose();
    }

    [Benchmark(Baseline = true, Description = "Lean one-line render (preview context)")]
    public string Render_Lean() => _lean.RenderPreview();

    [Benchmark(Description = "Rainbow powerline render (preview context)")]
    public string Render_Rainbow() => _rainbow.RenderPreview();

    [Benchmark(Description = "DirectorySegment.ShortenPath")]
    public string ShortenPath() => DirectorySegment.ShortenPath(_ctx.Cwd);

    [Benchmark(Description = "GitSegment.Render")]
    public string GitSegment_Render() => new GitSegment().Render(_ctx)!;

    [Benchmark(Description = "Ansi.VisibleLength over a colored line")]
    public int VisibleLength() =>
        Ansi.VisibleLength("\x1b[38;2;95;175;215m~/projects/w10k\x1b[0m main +2 !3 ?4");
}