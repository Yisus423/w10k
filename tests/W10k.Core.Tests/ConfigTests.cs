using W10k;
using W10k.Segments;
using Xunit;

namespace W10k.Core.Tests;

// S8: configure writes ~/.config/w10k/w10k.json and the prompt honors it.
public class ConfigTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "w10k-config-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void Load_MissingFile_YieldsDefaults()
    {
        var cfg = W10kConfig.Load(TempPath());
        Assert.Equal(PromptPreset.Lean, cfg.Preset);
        Assert.Equal(PromptSeparator.Nerd, cfg.Separator);
        Assert.False(cfg.TwoLine);
        Assert.False(cfg.TransientPrompt);
        Assert.False(cfg.RightPrompt);
        Assert.Equal(2000, cfg.DurationThresholdMs);
        Assert.Equal(50, cfg.WaitBudgetMs);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEveryField()
    {
        string path = TempPath();
        try
        {
            var cfg = new W10kConfig
            {
                Preset = PromptPreset.Rainbow,
                Separator = PromptSeparator.Ascii,
                TwoLine = true,
                TransientPrompt = true,
                RightPrompt = true,
                DurationThresholdMs = 3000,
                WaitBudgetMs = 80,
            };
            cfg.Save(path);

            var loaded = W10kConfig.Load(path);

            Assert.Equal(PromptPreset.Rainbow, loaded.Preset);
            Assert.Equal(PromptSeparator.Ascii, loaded.Separator);
            Assert.True(loaded.TwoLine);
            Assert.True(loaded.TransientPrompt);
            Assert.True(loaded.RightPrompt);
            Assert.Equal(3000, loaded.DurationThresholdMs);
            Assert.Equal(80, loaded.WaitBudgetMs);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Save_WritesEnumsAsNames_NotNumbers()
    {
        string path = TempPath();
        try
        {
            new W10kConfig { Preset = PromptPreset.Rainbow }.Save(path);
            string json = File.ReadAllText(path);
            Assert.Contains("\"Rainbow\"", json);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Load_UnknownPreset_FallsBackToDefaults_WithoutThrowing()
    {
        string path = TempPath();
        try
        {
            File.WriteAllText(path, "{ \"Version\": 1, \"Preset\": \"Nope\", \"Separator\": \"Nerd\" }");
            var cfg = W10kConfig.Load(path);
            Assert.Equal(PromptPreset.Lean, cfg.Preset);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Save_CreatesParentDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "w10k-cfg-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "sub", "w10k.json");
        try
        {
            new W10kConfig().Save(path);
            Assert.True(File.Exists(path));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void RenderConsole_ShowsProviderPath()
    {
        var cache = Path.Combine(Path.GetTempPath(), "w10k-rc-" + Guid.NewGuid().ToString("N") + ".json");
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: new W10kConfig());
        try
        {
            string s = eng.RenderConsole("Env:");
            Assert.Contains("Env:", s);
            Assert.DoesNotContain("unused-root", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_HidesRightPromptWhenTooNarrow()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-nr-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(20);
            Assert.DoesNotContain("3200ms", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_CommandAfterSign_RightPromptAtEdge()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-pc-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(100, "git status --short");
            string plain = System.Text.RegularExpressions.Regex.Replace(s, "\x1b\\[[0-9;]*m", "");
            // The command follows the sign, not the right prompt.
            int sign = plain.IndexOf('\u276f');
            int cmd = plain.IndexOf("git status --short");
            int dur = plain.IndexOf("3200ms");
            Assert.True(sign >= 0 && cmd > sign, "command must come after the sign");
            Assert.True(dur > cmd, "right prompt must come after the command");
            Assert.True(Ansi.VisibleLength(s) <= 100, $"visible {Ansi.VisibleLength(s)} > 100");
            Assert.DoesNotContain("3200ms)", plain.Substring(cmd, dur - cmd));
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderPreview_WithWidth_KeepsRightPromptInside()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-pw-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            string s = eng.RenderPreview(80);
            Assert.Contains("3200ms", s);
            Assert.True(Ansi.VisibleLength(s) <= 80, $"visible {Ansi.VisibleLength(s)} > 80");
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RenderTransient_IsJustTheSign()
    {
        var cache = Path.Combine(Path.GetTempPath(), "w10k-tr-" + Guid.NewGuid().ToString("N") + ".json");
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: new W10kConfig());
        try
        {
            string s = eng.RenderTransient();
            Assert.Contains("\u276f ", s);
            Assert.DoesNotContain("demo", s);
            Assert.DoesNotContain("main", s);
        }
        finally { eng.Dispose(); if (File.Exists(cache)) File.Delete(cache); }
    }

    [Fact]
    public void RightPrompt_RendersDurationExactlyOnce()
    {
        string cache = Path.Combine(Path.GetTempPath(), "w10k-rp-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new W10kConfig { RightPrompt = true, DurationThresholdMs = 1000 };
        var eng = new Engine("unused-root", store: new StatusCacheStore(cache), config: cfg);
        try
        {
            // The right prompt only exists when there is room for it.
            string s = eng.RenderPreview(80);
            Assert.Contains("3200ms", s);
            int count = s.Split("3200ms").Length - 1;
            Assert.Equal(1, count);
        }
        finally
        {
            eng.Dispose();
            if (File.Exists(cache)) File.Delete(cache);
        }
    }

    [Fact]
    public void Style_RainbowUsesPowerlineAndNerdGlyph()
    {
        var nerd = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.True(nerd.Powerline);
        Assert.Equal("\uE0B0", nerd.SeparatorGlyph);

        var ascii = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Ascii);
        Assert.Equal(">", ascii.SeparatorGlyph);
    }

    [Fact]
    public void Style_LeanIsPlainAndPresetColorsDiffer()
    {
        var lean = PromptStyle.ForPreset(PromptPreset.Lean, PromptSeparator.Nerd);
        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.False(lean.Powerline);
        Assert.NotEqual(lean.DirFg, rainbow.DirFg);
    }
}