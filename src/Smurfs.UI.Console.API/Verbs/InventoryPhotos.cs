using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a local photo inventory with optional authenticated catalog comparison.
/// </summary>
[Verb("inventory-photos", HelpText = "Preview metadata, SHA-256 duplicates and destination paths recursively without changing files.")]
public sealed class InventoryPhotos
{
    /// <summary>
    /// Gets or sets the root directory to inspect.
    /// </summary>
    [Option('s', "source", HelpText = "Local directory or named collection. Omit for the configured default.")]
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether to compare against the authenticated API catalog.
    /// </summary>
    [Option("repository", HelpText = "Compare digests and proposed destinations with the API. Requires sign-in.")]
    public bool Repository { get; set; }

    /// <summary>
    /// Gets or sets the existing local repository directory for physical destination checks.
    /// </summary>
    [Option("repository-root", HelpText = "Check local destinations under an existing absolute repository path. No files are written.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets the stable source collection ID for optional provenance checks.
    /// </summary>
    [Option("source-id", HelpText = "With --repository, check each matching original's source occurrence using this GUID.")]
    public Guid? SourceId { get; set; }

    internal string? CollectionName { get; set; }
}
