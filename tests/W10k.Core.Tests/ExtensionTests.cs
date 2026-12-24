using System.Diagnostics;
using System.Text.RegularExpressions;
using W10k;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S22/S23: synchronous custom items and async command items.
public class ExtensionTests
{
    private static Engine MakeEngine(W10kConfig cfg, ColorMode? mode = ColorMode.TrueColor)
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-ext-" + Guid.NewGuid().ToString("N") + ".json");
        return new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg, colorMode: mode);
    }

    private static W10kConfig OnlyLeft(params string[] items) => new()
    {
        Preset = PromptPreset.Lean,
        LeftItems = items,
        RightItems = Array.Empty<string>(),
    };

    private static string Plain(string s) => Regex.Replace(s, "\x1b\\[[0-9;]*m", "");

    [Fact]
    public void SyncItem_ReceivesContext_AndStylesThroughActiveStyle()
    {
        string seen = "";
        using var eng = MakeEngine(OnlyLeft("ctx"));
        eng.RegisterCustomItem("ctx", c =>
        {
            seen = $"{c.Cwd}|{c.Success}|{c.DurationMs}|{c.Ascii}|{c.Git?.Branch ?? "none"}|{c.Git?.Ahead}|{c.Git?.Staged}|{c.Git?.Untracked}|{c.Now:HH:mm:ss}";
            return new CustomItemResult("CTX", "#010203", "ansi:4");
        });

        string s = eng.RenderPreview(100);
        Assert.Contains("CTX", s);
        Assert.Contains("\x1b[44m", s);            // Background ansi:4 -> theme slot 4
        Assert.Contains("\x1b[38;2;1;2;3m", s);   // Foreground #010203 (TrueColor)
        Assert.EndsWith("projects\\demo|True|3200|False|main|1|2|4|16:23:42", seen);
    }

    [Fact]
    public void SyncItem_GitIsNullOutsideRepo()
    {
        string seen = "";
        using var eng = MakeEngine(OnlyLeft("gitctx"));
        eng.RegisterCustomItem("gitctx", c =>
        {
            seen = c.Git is null ? "no-git" : c.Git.Branch;
            return new CustomItemResult("G");
        });
        var ctx = new PromptContext
        {
            Cwd = "x",
            Success = false,
            Git = null,
            Style = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd),
        };
        Assert.Contains("G", eng.Compose(ctx, 100));
        Assert.Equal("no-git", seen);
    }

    [Fact]
    public void SyncItem_ExceptionOmitsItem_AndIsReported()
    {
        using var eng = MakeEngine(OnlyLeft("boom"));
        eng.RegisterCustomItem("boom", _ => throw new InvalidOperationException("kaput"));
        string s = eng.RenderPreview(100);
        Assert.DoesNotContain("boom", s);
        var diag = Assert.Single(eng.GetCustomItemDiagnostics());
        Assert.Equal("boom", diag.Name);
        Assert.Contains("kaput", diag.LastError);
        Assert.False(diag.Slow);
    }

    [Fact]
    public void SyncItem_SlowCallFlagged_WithSuggestionFields()
    {
        using var eng = MakeEngine(OnlyLeft("slowitem"));
        eng.RegisterCustomItem("slowitem", _ => { Thread.Sleep(70); return new CustomItemResult("SLOW"); });
        string s = eng.RenderPreview(100);
        Assert.Contains("SLOW", s);
        var diag = Assert.Single(eng.GetCustomItemDiagnostics());
        Assert.True(diag.Slow, $"expected >50ms, got {diag.LastMs}");
        Assert.True(diag.LastMs >= 50);
    }

    [Fact]
    public void SyncItem_WinsOverCommandItem_ForSameName()
    {
        using var eng = MakeEngine(OnlyLeft("dual"));
        eng.RegisterCustomItem("dual", _ => new CustomItemResult("SYNC"));
        eng.RegisterCommandItem("dual", new CommandItemDescriptor
        {
            Command = "w10k-definitely-not-a-command-xyz",
            Prefix = "CMD ",
        });
        string s = Plain(eng.RenderPreview(100));
        Assert.Contains("SYNC", s);
        Assert.DoesNotContain("CMD", s);
    }

    [Fact]
    public void CommandItem_FirstRenderEmpty_ThenCachedValueAppears()
    {
        using var eng = MakeEngine(OnlyLeft("probe"));
        eng.RegisterCommandItem("probe", new CommandItemDescriptor
        {
            Command = "pwsh",
            Arguments = "-NoProfile -Command \"Write-Output w10k-v42\"",
            Format = "{value}",
            Prefix = "tool ",
            CacheMs = 60000,
            TimeoutMs = 15000,
        });

        string first = Plain(eng.RenderPreview(100));
        Assert.DoesNotContain("tool w10k-v42", first);

        string last = WaitForRender(eng, "tool w10k-v42", 15000);
        Assert.Contains("tool w10k-v42", last);
        var diag = Assert.Single(eng.GetCommandItemDiagnostics());
        Assert.Equal("probe", diag.Name);
        Assert.True(diag.CachedDirectories >= 1);
        Assert.Null(diag.LastError);
        Assert.Equal(0, diag.Pending);
        Assert.True(eng.CommandCacheEntries >= 1);
    }

    [Fact]
    public void CommandItem_TimeoutKillsProcess_AndReportsError()
    {
        using var eng = MakeEngine(OnlyLeft("slowcmd"));
        eng.RegisterCommandItem("slowcmd", new CommandItemDescriptor
        {
            Command = "pwsh",
            Arguments = "-NoProfile -Command \"Start-Sleep -Seconds 5\"",
            TimeoutMs = 200,
            CacheMs = 60000,
        });

        _ = eng.RenderPreview(100);
        string? error = WaitForCommandError(eng, 6000);
        Assert.NotNull(error);
        Assert.Contains("timed out", error);
        // No cached value was produced, so the item renders nothing.
        Assert.DoesNotContain("Start-Sleep", Plain(eng.RenderPreview(100)));
    }

    [Fact]
    public void CommandItem_MissingExecutable_ReportsStartError()
    {
        using var eng = MakeEngine(OnlyLeft("missing"));
        eng.RegisterCommandItem("missing", new CommandItemDescriptor
        {
            Command = "w10k-definitely-not-a-command-xyz",
            TimeoutMs = 2000,
        });
        _ = eng.RenderPreview(100);
        string? error = WaitForCommandError(eng, 5000);
        Assert.NotNull(error);
        Assert.Contains("could not start", error);
    }

    [Fact]
    public void CommandItem_FormatOutput_AppliesPatternFormatAffixes()
    {
        var d = new CommandItemDescriptor
        {
            Pattern = "v(?<value>[\\d.]+)",
            Format = "[{value}]",
            Prefix = "node ",
            Suffix = " !",
        };
        Assert.Equal("node [18.3.0] !", CommandItemManager.FormatOutput("v18.3.0\r\n", d, out string? error));
        Assert.Null(error);

        // Numbered group fallback when the regex has no named 'value'.
        var numbered = new CommandItemDescriptor { Pattern = "(\\d+)", Format = "n{value}" };
        Assert.Equal("n7", CommandItemManager.FormatOutput("build 7", numbered, out _));

        var noMatch = new CommandItemDescriptor { Pattern = "nope" };
        Assert.Null(CommandItemManager.FormatOutput("hello", noMatch, out string? missError));
        Assert.Contains("Pattern did not match", missError);

        var badPattern = new CommandItemDescriptor { Pattern = "(" };
        Assert.Null(CommandItemManager.FormatOutput("hello", badPattern, out string? badError));
        Assert.Contains("invalid Pattern", badError);

        var empty = new CommandItemDescriptor();
        Assert.Null(CommandItemManager.FormatOutput("   \r\n", empty, out string? emptyError));
        Assert.Contains("no output", emptyError);
    }

    [Fact]
    public void RightPrompt_CustomItemsRenderInline_AfterDurationBlock()
    {
        var cfg = new W10kConfig
        {
            Preset = PromptPreset.Lean,
            LeftItems = new[] { "dir" },
            RightItems = new[] { "duration", "tag" },
            DurationThresholdMs = 1000,
        };
        using var eng = MakeEngine(cfg);
        eng.RegisterCustomItem("tag", c => new CustomItemResult("R" + (c.Git?.Untracked ?? -1)));
        string plain = Plain(eng.RenderPreview(100));
        int dur = plain.IndexOf("3s", StringComparison.Ordinal);
        int tag = plain.IndexOf("R4", StringComparison.Ordinal);
        Assert.True(dur >= 0, "duration right block present");
        Assert.True(tag > dur, "custom right item follows the duration");
        Assert.DoesNotContain("main", plain); // only the explicit left item (dir) rendered
    }

    private static string WaitForRender(Engine eng, string needle, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        string last = "";
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            last = eng.RenderPreview(100);
            if (last.Contains(needle, StringComparison.Ordinal)) return last;
            Thread.Sleep(40);
        }
        return last;
    }

    private static string? WaitForCommandError(Engine eng, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            _ = eng.RenderPreview(100);
            var diag = eng.GetCommandItemDiagnostics();
            if (diag.Count > 0 && diag[0].LastError is not null && diag[0].Pending == 0)
                return diag[0].LastError;
            Thread.Sleep(40);
        }
        var final = eng.GetCommandItemDiagnostics();
        return final.Count > 0 ? final[0].LastError : null;
    }
}
