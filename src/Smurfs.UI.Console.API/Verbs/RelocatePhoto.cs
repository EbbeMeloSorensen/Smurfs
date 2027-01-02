using CommandLine;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.UI.Console.API.Verbs;

/// <summary>
/// Previews a managed original's location or explicitly applies verified relocation.
/// </summary>
[Verb("relocate-photos", HelpText = "Preview pending placements. Combine year and directory filters or select one asset. Use --apply to copy and update the catalog.")]
public sealed class RelocatePhotos : PhotoReportOptions
{
    /// <summary>
    /// Gets or sets the managed original to reconcile.
    /// </summary>
    [Option("asset-id", HelpText = "Managed photo asset GUID.")]
    public Guid? AssetId { get; set; }

    /// <summary>
    /// Gets or sets the current year folder to select.
    /// </summary>
    [Option("from-year", HelpText = "Current managed year (YYYY or UnknownYear).")]
    public string? FromYear { get; set; }

    /// <summary>
    /// Gets or sets the target year filter without changing any dates.
    /// </summary>
    [Option("to-year", HelpText = "Accepted target year (YYYY or UnknownYear).")]
    public string? ToYear { get; set; }

    /// <summary>
    /// Gets or sets the exact repository-relative directory to select.
    /// </summary>
    [Option("from-directory", HelpText = "Exact current folder, e.g. Photos/1975/Holiday.")]
    public string? FromDirectory { get; set; }

    internal RelocationSelection Selection => new(AssetId, FromYear, ToYear, FromDirectory?.Replace('\\', '/'));

    /// <summary>
    /// Gets or sets the existing repository root.
    /// </summary>
    [Option("repository-root", HelpText = "Absolute local repository directory.")]
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Gets or sets whether to publish a verified copy and switch the registered location.
    /// </summary>
    [Option("apply", HelpText = "Write all selected moves and retire verified previous copies. Omit for a read-only preview.")]
    public bool Apply { get; set; }
}
