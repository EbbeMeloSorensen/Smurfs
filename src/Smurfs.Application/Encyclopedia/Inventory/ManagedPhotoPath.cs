using System.Globalization;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Shares the portable managed path rules between the catalog and local repository.
/// </summary>
public static class ManagedPhotoPath
{
    /// <summary>
    /// Top-level directory for managed photographs.
    /// </summary>
    public const string Root = "Photos";

    /// <summary>
    /// Rejects paths outside the managed year and filename layout.
    /// </summary>
    public static void Validate(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        if (!IsValid(relativePath))
        {
            throw new ArgumentException("Expected Photos/<year or UnknownYear>/[subfolder/]<filename>.");
        }
    }

    /// <summary>
    /// Checks the flat layout and the one-folder layout with either path separator.
    /// </summary>
    public static bool IsValid(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return false;
        }

        var parts = relativePath.Replace('\\', '/').Split('/');
        return parts.Length is 3 or 4 && parts[0].Equals(Root, StringComparison.OrdinalIgnoreCase) &&
            (parts[1].Equals("UnknownYear", StringComparison.OrdinalIgnoreCase) ||
                (parts[1].Length == 4 && parts[1] != "0000" && parts[1].All(char.IsAsciiDigit))) &&
            (parts.Length == 3 || ValidSubfolder(parts[2])) && ValidName(parts[^1]);
    }

    /// <summary>
    /// Reads the descriptive folder from a managed path, leaving legacy flat locations unchanged.
    /// </summary>
    public static string? Subfolder(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Length == 4 && IsValid(path) ? parts[2] : null;
    }

    /// <summary>
    /// Accepts one unambiguous portable folder name.
    /// </summary>
    public static bool ValidSubfolder(string? name) =>
        name != null && name == name.Trim() && name.Length <= 255 && ValidName(name);

    private static bool ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.EndsWith(' ') ||
            name.Any(c => char.IsControl(c) || c is '/' or '\\' || "<>:\"|?*".Contains(c)))
        {
            return false;
        }

        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789\u00b9\u00b2\u00b3".Contains(stem[3]));
    }

    /// <summary>
    /// Builds the expected directory using a local calendar year and optional descriptive folder.
    /// </summary>
    public static string Folder(int? year, string? subfolder = null)
    {
        if (year is < 1 or > 9999 || (subfolder != null && !ValidSubfolder(subfolder)))
        {
            throw new ArgumentException("Supply a calendar year from 0001 to 9999 and at most one safe subfolder.");
        }

        var parent = Root + "/" + (year?.ToString("D4", CultureInfo.InvariantCulture) ?? "UnknownYear");
        return subfolder == null ? parent : parent + "/" + subfolder;
    }

    internal static IEnumerable<string> Candidates(string name, int? year, string hash, string? subfolder = null, bool numericFallback = true)
    {
        if (!ValidName(name))
        {
            throw new ArgumentException("Unsafe original filename.");
        }

        var folder = Folder(year, subfolder) + "/";
        yield return folder + name;

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        for (var length = 8; length <= hash.Length; length += 4)
        {
            yield return $"{folder}{stem}_{hash[..length]}{extension}";
        }

        if (!numericFallback)
        {
            yield break;
        }

        // Even a full digest suffix can already be an original filename.
        for (var index = 2; ; index++)
        {
            yield return $"{folder}{stem}_{hash}_{index}{extension}";
        }
    }
}
