using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a local photo inventory with optional authenticated catalog comparison.
/// </summary>
[Verb("inventory-photos", HelpText = "Preview metadata, SHA-256 duplicates and destination paths without changing files.")]
public sealed class InventoryPhotos : PhotoSourceOptions
{
    /// <summary>
    /// Gets or sets whether to compare against the authenticated API catalog.
    /// </summary>
    [Option("repository", HelpText = "Compare digests and proposed destinations with the API. Requires sign-in.")]
    public bool Repository { get; set; }

    /// <summary>
    /// Gets or sets the preferred capture year for new photos.
    /// </summary>
    [Option("year", HelpText = "Prefer this four-digit year for new photos and flag conflicts.")]
    public string? Year { get; set; }

    /// <summary>
    /// Gets or sets one descriptive folder below the year.
    /// </summary>
    [Option("subfolder", HelpText = "Propose one descriptive folder beneath the year.")]
    public string? Subfolder { get; set; }

    /// <summary>
    /// Gets or sets an explanation for the accepted date.
    /// </summary>
    [Option("date-evidence", HelpText = "Explain dating evidence, with or without a supplied year.")]
    public string? DateEvidence { get; set; }

    /// <summary>
    /// Gets or sets the report encoding.
    /// </summary>
    [Option("format", Default = "text", HelpText = "text, csv or json (JSON Lines).")]
    public string Format { get; set; } = "text";

    /// <summary>
    /// Gets or sets a new report file outside the source and repository.
    /// </summary>
    [Option("output", HelpText = "New report path outside the source and repository. Existing files are protected.")]
    public string? Output { get; set; }

    /// <summary>
    /// Gets or sets the text detail selection.
    /// </summary>
    [Option("show", HelpText = "Text details: all, conflicts, duplicates or errors. Exports always include every row.")]
    public string? Show { get; set; }

    internal string? CollectionName { get; set; }
}
