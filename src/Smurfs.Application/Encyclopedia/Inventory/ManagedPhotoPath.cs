namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Shares the portable managed path rules between the catalog and local repository.
/// </summary>
public static class ManagedPhotoPath
{
    /// <summary>
    /// Rejects paths outside the managed year and filename layout.
    /// </summary>
    public static void Validate(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var parts = relativePath.Replace('\\', '/').Split('/');
        if (parts.Length != 3 || !parts[0].Equals("Originals", StringComparison.OrdinalIgnoreCase) ||
            !(parts[1].Equals("UnknownYear", StringComparison.OrdinalIgnoreCase) ||
              (parts[1].Length == 4 && parts[1] != "0000" && parts[1].All(char.IsAsciiDigit))) ||
            !ValidName(parts[2]))
        {
            throw new ArgumentException("Expected a safe Originals/<year or UnknownYear>/<filename> destination.");
        }
    }

    private static bool ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.EndsWith(' ') ||
            name.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c)))
        {
            return false;
        }

        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789\u00b9\u00b2\u00b3".Contains(stem[3]));
    }
}
