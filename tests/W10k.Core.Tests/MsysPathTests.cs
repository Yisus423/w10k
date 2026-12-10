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

    // gitstatus reports the repo workdir as POSIX; the engine needs Windows paths to
    // decide whether a directory belongs to an already-cached repository.
    [Fact]
    public void FromPosix_DrivePath_BecomesWindows()
        => Assert.Equal(@"C:\Users\jesus\src", MsysPath.FromPosix("/c/Users/jesus/src"));

    [Fact]
    public void FromPosix_DriveRoot_BecomesWindowsRoot()
        => Assert.Equal(@"D:\", MsysPath.FromPosix("/d"));

    [Fact]
    public void FromPosix_UncPath_KeepsDoubleBackslash()
        => Assert.Equal(@"\\server\share\repo", MsysPath.FromPosix("//server/share/repo"));
}