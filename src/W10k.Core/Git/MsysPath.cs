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
}