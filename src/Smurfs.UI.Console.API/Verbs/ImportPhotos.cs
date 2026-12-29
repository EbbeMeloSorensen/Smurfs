using CommandLine;
using Smurfs.Infrastructure.Photos;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests verified copying and authenticated registration.
/// </summary>
[Verb("import-photos", HelpText = "Verify local originals and register each source occurrence with the API. Requires sign-in.")]
public sealed class ImportPhotos : PhotoPlacementOptions
{
}

/// <summary>
/// Supplies the same placement and evidence options for preview and recoverable import.
/// </summary>
public abstract class PhotoPlacementOptions : PhotoSourceOptions
{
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

/// <summary>
/// Requests a read-only assessment of source copies and their logical sizes.
/// </summary>
[Verb("cleanup-photos", HelpText = "Assess source copies and potential savings without deleting files. Requires sign-in.")]
public sealed class CleanupPhotos : PhotoSourceOptions
{
}

/// <summary>
/// Selects a named source or an explicit folder and collection ID.
/// </summary>
public abstract class PhotoSourceOptions
{
    /// <summary>
    /// Gets or sets the separate source tree to inventory.
    /// </summary>
    [Option('s', "source", HelpText = "Named collection or local folder. Omit for the configured default.")]
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the starting directory relative to the collection root.
    /// </summary>
    [Option("directory", HelpText = "Relative folder within the source. Defaults to the source root.")]
    public string? Directory { get; set; }

    /// <summary>
    /// Gets or sets whether to include files in descendant folders.
    /// </summary>
    [Option("recursive", HelpText = "Include descendants of the selected folder. Otherwise process direct files only.")]
    public bool Recursive { get; set; }

    internal PhotoSourceSelection Selection => new(Directory, Recursive);

    /// <summary>
    /// Gets or sets the existing repository directory, overriding local settings.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets the persistent identifier of this source collection.
    /// </summary>
    [Option("source-id", HelpText = "Collection GUID for an explicit folder. Inventory requires --repository with this option.")]
    public Guid? SourceId { get; set; }
}
