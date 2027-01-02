namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Describes one interpretation limitation at import time.
/// </summary>
public sealed record MetadataFinding(string Code, string Severity, string Origin, string Message)
{
    /// <summary>
    /// Downgrades only the two verified Apple extension tags.
    /// </summary>
    public static MetadataFinding Classify(string origin, string message) =>
        origin == "Apple Makernote" && message is "Invalid TIFF tag format code 16 for tag 0x0017" or
            "Invalid TIFF tag format code 16 for tag 0x0025"
        ? new("appleExtension", "information", origin, message)
        : new("interpretation", "warning", origin, message);
}
