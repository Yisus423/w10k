namespace W10k.Segments;

/// <summary>Shortened path (S7): ~/P/w/src, keeping the last two components intact.</summary>
public sealed class DirectorySegment : IPromptSegment
{
    public string? Render(PromptContext ctx) =>
        ctx.Style.Block(ShortenPath(ctx.Cwd), ctx.Style.DirFg, ctx.Style.DirBlockText);

    public static string ShortenPath(string cwd, string? home = null)
    {
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string p = cwd.Replace('\\', '/');
        string h = (home ?? string.Empty).Replace('\\', '/');
        if (!string.IsNullOrEmpty(h) && p.StartsWith(h, StringComparison.OrdinalIgnoreCase))
            p = "~" + p[h.Length..];

        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 2) return p;

        for (int i = 0; i < parts.Length - 2; i++)
        {
            string s = parts[i];
            if (s.Length > 1 && s != "~" && !s.EndsWith(':'))
                parts[i] = s[..1];
        }
        return string.Join('/', parts);
    }
}
