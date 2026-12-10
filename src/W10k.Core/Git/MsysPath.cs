namespace W10k.Git;

/// <summary>
/// Translates native Windows paths to the POSIX form the MSYS2 gitstatusd expects
/// (see S12: the official Windows daemon links against msys-2.0.dll).
/// </summary>
public static class MsysPath
{
    public static string ToPosix(string windowsPath)
    {
        if (string.IsNullOrEmpty(windowsPath)) return "/";

        string p = windowsPath.Replace('\\', '/');

        // Long-path prefix: \\?\C:\x  ->  C:\x
        if (p.StartsWith("//?/", StringComparison.Ordinal)) p = p[4..];
        if (p.StartsWith("//./", StringComparison.Ordinal)) p = p[4..];

        string result;
        if (p.StartsWith("//", StringComparison.Ordinal))
        {
            result = p; // UNC: \\server\share -> //server/share
        }
        else if (p.Length >= 2 && p[1] == ':')
        {
            char drive = char.ToLowerInvariant(p[0]);
            string rest = p.Length > 2 ? p[2..] : "";
            if (!rest.StartsWith('/')) rest = "/" + rest;
            result = "/" + drive + rest;
        }
        else if (p.StartsWith('/'))
        {
            result = p;
        }
        else
        {
            result = "/" + p; // best effort for a relative path
        }

        if (result.Length > 1 && result.EndsWith('/')) result = result[..^1];
        return result;
    }

    /// <summary>
    /// Inverse of <see cref="ToPosix"/>. gitstatus reports the repo workdir in POSIX form;
    /// the engine compares it with Windows directory paths to reuse a warm repo status.
    /// </summary>
    public static string FromPosix(string posix)
    {
        if (string.IsNullOrEmpty(posix)) return string.Empty;

        if (posix.StartsWith("//", StringComparison.Ordinal)) // UNC
            return posix.Replace('/', '\\');

        if (posix.Length >= 2 && posix[0] == '/' && char.IsLetter(posix[1]))
        {
            char drive = char.ToUpperInvariant(posix[1]);
            if (posix.Length == 2) return drive + ":\\";
            return drive + ":\\" + posix[2..].TrimStart('/').Replace('/', '\\');
        }

        return posix.Replace('/', '\\');
    }
}