using W10k;
using Xunit;

namespace W10k.Core.Tests;

public class AnsiTests
{
    // S3: ANSI TrueColor is emitted as \e[38;2;r;g;bm
    [Fact]
    public void Fg_EncodesTrueColor()
        => Assert.Equal("\x1b[38;2;95;175;255m", Ansi.Fg(0x5f, 0xaf, 0xff));

    // Width accounting must ignore SGR so a padded right prompt lines up.
    [Fact]
    public void VisibleLength_IgnoresSgr()
        => Assert.Equal(3, Ansi.VisibleLength("\x1b[38;2;1;2;3mabc\x1b[0m"));

    [Fact]
    public void VisibleLength_PlainText_IsLength()
        => Assert.Equal(5, Ansi.VisibleLength("~/src"));
}