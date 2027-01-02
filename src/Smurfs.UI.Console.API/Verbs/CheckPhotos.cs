using CommandLine;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Requests a read-only comparison of local originals and registered assets.
/// </summary>
[Verb("check-photos", HelpText = "Verify all originals without modifying files. Extra duplicates and unregistered files alone warn and return 0.")]
public sealed class CheckPhotos : PhotoReportOptions
{
    /// <summary>
    /// Gets or sets whether to assess unpaired legacy data before adoption.
    /// </summary>
    [Option("legacy", HelpText = "Assess an unpaired repository and catalog without adopting them.")]
    public bool Legacy { get; set; }

    /// <summary>
    /// Gets or sets the repository directory, overriding local settings.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }
}

/// <summary>
/// Selects console presentation or a complete report in a new file.
/// </summary>
public abstract class PhotoReportOptions
{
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
    [Option("show", HelpText = "Text details: all or errors. Use duplicates for checks, eligible, retained, directories or removable-directories for removal, conflicts, warnings, metadata or duplicates for preview/import.")]
    public string? Show { get; set; }
}
