using System.Buffers.Binary;
using System.Text;

namespace W10k.SystemInfo;

/// <summary>One installed font face and the names Windows (and Windows Terminal) accept for it.</summary>
public sealed record InstalledFont(string FilePath, string Family, string? TypographicFamily)
{
    /// <summary>
    /// GDI+ reports the legacy family (nameID 1); Windows Terminal's picker uses the typographic
    /// family (nameID 16). Both identify the same installed face, so both are valid config values.
    /// </summary>
    public IReadOnlyList<string> Names =>
        TypographicFamily is { Length: > 0 } t && !string.Equals(t, Family, StringComparison.Ordinal)
            ? new[] { Family, t }
            : new[] { Family };

    public bool Matches(string face) =>
        string.Equals(face, Family, StringComparison.OrdinalIgnoreCase) ||
        (TypographicFamily is { Length: > 0 } t && string.Equals(face, t, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads the <c>name</c> table of installed fonts. Windows Terminal silently falls back to another
/// font when a configured face is not installed, which turns Nerd Font glyphs into '?', so the
/// real family names are the only trustworthy source for "is this font there?".
/// </summary>
public static class FontCatalog
{
    private const uint Ttcf = 0x74746366; // "ttcf"

    /// <summary>Directories Windows installs fonts into (per-user first).</summary>
    public static IEnumerable<string> FontDirectories()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (local.Length > 0) yield return Path.Combine(local, "Microsoft", "Windows", "Fonts");
        string windir = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows";
        yield return Path.Combine(windir, "Fonts");
    }

    /// <summary>Every face found in the standard font directories. Unreadable files are skipped.</summary>
    public static IReadOnlyList<InstalledFont> Installed()
    {
        var fonts = new List<InstalledFont>();
        foreach (string dir in FontDirectories())
        {
            if (!Directory.Exists(dir)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.tt*"); }
            catch { continue; }
            foreach (string file in files)
            {
                try { fonts.AddRange(ReadFile(file)); }
                catch { /* a broken or in-use font never breaks the diagnostic */ }
            }
        }
        return fonts;
    }

    /// <summary>Faces that answer to <paramref name="face"/>, matched on either accepted name.</summary>
    public static IReadOnlyList<InstalledFont> Find(string face, IEnumerable<InstalledFont>? fonts = null)
    {
        if (string.IsNullOrWhiteSpace(face)) return Array.Empty<InstalledFont>();
        IEnumerable<InstalledFont> all = fonts ?? Installed();
        return all.Where(f => f.Matches(face)).ToList();
    }

    /// <summary>Reads one font file; a TrueType collection yields every contained face.</summary>
    public static IReadOnlyList<InstalledFont> ReadFile(string path)
    {
        var found = new List<InstalledFont>();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < 12) return found;

        stream.Position = 0;
        uint first = ReadU32(stream);
        if (first == Ttcf)
        {
            stream.Position = 8;
            uint count = ReadU32(stream);
            if (count > 256) count = 256;
            var offsets = new List<long>();
            for (uint i = 0; i < count; i++)
            {
                if (stream.Position + 4 > stream.Length) break;
                uint off = ReadU32(stream);
                if (off + 12 <= stream.Length) offsets.Add(off);
            }
            foreach (long off in offsets)
            {
                var face = ReadFace(path, stream, off);
                if (face is not null) found.Add(face);
            }
            return found;
        }

        var single = ReadFace(path, stream, 0);
        if (single is not null) found.Add(single);
        return found;
    }

    /// <summary>sfnt table records and name records are big-endian, unlike BinaryReader defaults.</summary>
    private static uint ReadU32(Stream stream)
    {
        Span<byte> b = stackalloc byte[4];
        ReadExactly(stream, b);
        return BinaryPrimitives.ReadUInt32BigEndian(b);
    }

    private static ushort ReadU16(Stream stream)
    {
        Span<byte> b = stackalloc byte[2];
        ReadExactly(stream, b);
        return BinaryPrimitives.ReadUInt16BigEndian(b);
    }

    private static void ReadExactly(Stream stream, Span<byte> buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = stream.Read(buffer[read..]);
            if (n <= 0) throw new EndOfStreamException();
            read += n;
        }
    }

    private static InstalledFont? ReadFace(string path, Stream stream, long sfnt)
    {
        if (sfnt + 12 > stream.Length) return null;
        stream.Position = sfnt + 4;
        ushort numTables = ReadU16(stream);
        if (numTables == 0 || numTables > 512) return null;

        long nameTable = -1;
        int nameLength = 0;
        for (int i = 0; i < numTables; i++)
        {
            long rec = sfnt + 12 + i * 16L;
            if (rec + 16 > stream.Length) break;
            stream.Position = rec;
            uint tag = ReadU32(stream);
            ReadU32(stream); // checksum
            uint offset = ReadU32(stream);
            uint length = ReadU32(stream);
            if (tag == 0x6E616D65) // "name"
            {
                nameTable = offset;
                nameLength = (int)Math.Min(length, 1 << 20);
                break;
            }
        }
        if (nameTable < 0 || nameLength < 6 || nameTable + nameLength > stream.Length) return null;

        byte[] raw = new byte[nameLength];
        stream.Position = nameTable;
        int read = stream.Read(raw, 0, nameLength);
        if (read < 6) return null;

        var (family, typographic) = ReadNames(raw);
        if (string.IsNullOrEmpty(family) && string.IsNullOrEmpty(typographic)) return null;
        return new InstalledFont(path, family ?? typographic!, typographic);
    }
    private static (string? Family, string? Typographic) ReadNames(byte[] t)
    {
        ushort count = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(2, 2));
        int strings = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(4, 2));
        string? family = null, typographic = null;

        // Windows records (platform 3) are authoritative; fall back to Macintosh (platform 1).
        for (int pass = 0; pass < 2; pass++)
        {
            ushort wantPlatform = pass == 0 ? (ushort)3 : (ushort)1;
            for (int i = 0; i < count; i++)
            {
                int rec = 6 + i * 12;
                if (rec + 12 > t.Length) break;
                ushort platform = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(rec, 2));
                if (platform != wantPlatform) continue;
                ushort nameId = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(rec + 6, 2));
                if (nameId != 1 && nameId != 16) continue;
                int length = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(rec + 8, 2));
                int offset = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(rec + 10, 2));
                int start = strings + offset;
                if (start < 0 || start + length > t.Length) continue;

                string value = platform == 3
                    ? Encoding.BigEndianUnicode.GetString(t, start, length)
                    : Encoding.Latin1.GetString(t, start, length);
                value = value.Trim('\0', ' ');
                if (value.Length == 0) continue;
                if (nameId == 1) family ??= value;
                else typographic ??= value;
            }
            if (family is not null || typographic is not null) break;
        }
        return (family, typographic);
    }
}