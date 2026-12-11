using System.Text;
using W10k.Segments;
using W10k.SystemInfo;
using W10k.Text;
using Xunit;

namespace W10k.Core.Tests;

// S13: the prompt never prints '?' because the console encoding cannot carry a glyph.
public class GlyphAndFontTests
{
    [Fact]
    public void Utf8_CarriesEveryPromptGlyph()
    {
        foreach (string glyph in GlyphSupport.PromptGlyphs)
            Assert.True(GlyphSupport.CanRoundTrip(new UTF8Encoding(false), glyph), glyph);
    }

    [Theory]
    [InlineData("\uE0B0")] // powerline separator
    [InlineData("\u276F")] // ❯
    [InlineData("\u2191")] // ↑
    public void Latin1_CannotCarryNonAsciiGlyphs(string glyph)
        => Assert.False(GlyphSupport.CanRoundTrip(Encoding.Latin1, glyph));

    [Fact]
    public void Ascii_CannotCarryNonAsciiGlyphs()
        => Assert.False(GlyphSupport.CanRoundTrip(Encoding.ASCII, "\u276F"));

    [Fact]
    public void PureStyle_DoesNotDemandThePowerlineSeparator()
    {
        // Pure is not powerline, so an encoding without U+E0B0 is still good enough for its ❯.
        var pure = PromptStyle.ForPreset(PromptPreset.Pure, PromptSeparator.Nerd);
        Assert.False(pure.Powerline);
        Assert.True(GlyphSupport.CanRender(pure, new UTF8Encoding(false)));
    }

    [Fact]
    public void RainbowStyle_DemandsThePowerlineSeparator()
    {
        var rainbow = PromptStyle.ForPreset(PromptPreset.Rainbow, PromptSeparator.Nerd);
        Assert.True(rainbow.Powerline);
        Assert.False(GlyphSupport.CanRender(rainbow, Encoding.ASCII));
    }

    [Fact]
    public void Engine_ReportsWhetherTheConsoleCanRenderItsStyle()
    {
        using var engine = new Engine(AppContext.BaseDirectory);
        engine.ApplyConfig(new W10kConfig { Preset = PromptPreset.Rainbow, Separator = PromptSeparator.Nerd });
        Assert.True(engine.CanRenderGlyphs(new UTF8Encoding(false)));
        Assert.False(engine.CanRenderGlyphs(Encoding.ASCII));

        engine.ApplyConfig(new W10kConfig { Preset = PromptPreset.Lean, Separator = PromptSeparator.Ascii });
        Assert.True(engine.CanRenderGlyphs(Encoding.ASCII));
    }

    [Fact]
    public void FontCatalog_ReadsBothFamilyNamesFromTheNameTable()
    {
        // A minimal sfnt whose name table carries nameID 1 (legacy family) and nameID 16
        // (typographic family) as Windows UTF-16BE records.
        byte[] font = MinimalFont.Build("JetBrainsMono NF", "JetBrainsMono Nerd Font");
        string path = Path.Combine(Path.GetTempPath(), "w10k-test-" + Guid.NewGuid().ToString("N") + ".ttf");
        File.WriteAllBytes(path, font);
        try
        {
            var face = Assert.Single(FontCatalog.ReadFile(path));
            Assert.Equal("JetBrainsMono NF", face.Family);
            Assert.Equal("JetBrainsMono Nerd Font", face.TypographicFamily);
            Assert.True(face.Matches("JetBrainsMono NF"));
            Assert.True(face.Matches("JetBrainsMono Nerd Font"));
            Assert.True(face.Matches("jetbrainsmono nerd font")); // Windows face matching is case-insensitive
            Assert.False(face.Matches("MesloLGS NF"));
            Assert.Equal(2, face.Names.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void FontCatalog_RejectsAFaceThatIsNotInstalled()
        => Assert.Empty(FontCatalog.Find("Definitely Not A Font 12345", Array.Empty<InstalledFont>()));

    /// <summary>Builds the smallest valid sfnt with a single name table.</summary>
    private static class MinimalFont
    {
        public static byte[] Build(string family, string typographic)
        {
            byte[] strings = Concat(Utf16Be(family), Utf16Be(typographic));
            const int recordCount = 2;
            const int stringOffset = 6 + recordCount * 12;
            int nameLength = stringOffset + strings.Length;

            var name = new List<byte>();
            name.AddRange(Be16(0)); // format
            name.AddRange(Be16(recordCount));
            name.AddRange(Be16(stringOffset));
            name.AddRange(Record(1, 0, family.Length * 2));
            name.AddRange(Record(16, family.Length * 2, typographic.Length * 2));
            name.AddRange(strings);

            int tableOffset = 12 + 16;
            var file = new List<byte>();
            file.AddRange(new byte[] { 0, 1, 0, 0 }); // TrueType outlines
            file.AddRange(Be16(1)); // one table
            file.AddRange(Be16(0)); // searchRange
            file.AddRange(Be16(0)); // entrySelector
            file.AddRange(Be16(0)); // rangeShift
            file.AddRange(Encoding.ASCII.GetBytes("name"));
            file.AddRange(Be32(0)); // checksum is irrelevant to the reader
            file.AddRange(Be32((uint)tableOffset));
            file.AddRange(Be32((uint)nameLength));
            file.AddRange(name);
            return file.ToArray();
        }

        private static byte[] Record(ushort id, int offset, int length)
        {
            var r = new List<byte>();
            r.AddRange(Be16(3)); // Windows
            r.AddRange(Be16(1)); // Unicode BMP
            r.AddRange(Be16(0x0409)); // en-US
            r.AddRange(Be16(id));
            r.AddRange(Be16((ushort)length));
            r.AddRange(Be16((ushort)offset));
            return r.ToArray();
        }

        private static byte[] Utf16Be(string s) => Encoding.BigEndianUnicode.GetBytes(s);
        private static byte[] Be16(int v) => new[] { (byte)(v >> 8), (byte)v };
        private static byte[] Be32(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

        private static byte[] Concat(params byte[][] parts)
        {
            var all = new List<byte>();
            foreach (var p in parts) all.AddRange(p);
            return all.ToArray();
        }
    }
}