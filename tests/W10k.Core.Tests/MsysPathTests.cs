using W10k.Git;
using Xunit;

namespace W10k.Core.Tests;

public class MsysPathTests
{
    // S12: gitstatusd on Windows is an MSYS2 binary and needs POSIX paths.
    [Fact]
    public void DrivePath_BecomesSlashDrive()
        => Assert.Equal("/c/Users/jesus/src", MsysPath.ToPosix(@"C:\Users\jesus\src"));

    [Fact]
    public void DriveIsLowercased_AndRootHasNoTrailingSlash()
        => Assert.Equal("/d", MsysPath.ToPosix(@"D:\"));

    [Fact]
    public void UncPath_KeepsDoubleSlash()
        => Assert.Equal("//server/share/repo", MsysPath.ToPosix(@"\\server\share\repo"));

    [Fact]
    public void PosixPath_IsUnchanged()
        => Assert.Equal("/c/Users/x", MsysPath.ToPosix("/c/Users/x"));

    [Fact]
    public void EmptyPath_BecomesRoot()
        => Assert.Equal("/", MsysPath.ToPosix(""));
}