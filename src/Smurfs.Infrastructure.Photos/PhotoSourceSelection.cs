using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Selects a starting directory without changing the root used for occurrence paths.
/// </summary>
public sealed class PhotoSourceSelection
{
    /// <summary>
    /// Accepts portable relative components only. An omitted directory selects the source root.
    /// </summary>
    public PhotoSourceSelection(string? directory = null, bool recursive = false)
    {
        Recursive = recursive;
        if (directory == null)
        {
            return;
        }

        var parts = directory.Split('/', '\\');
        if (parts.Any(part => string.IsNullOrWhiteSpace(part) || part is "." or ".." ||
            part.EndsWith('.') || part.EndsWith(' ') || part.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c))))
        {
            throw new ArgumentException("Use --directory with a relative child path, without empty components, . or .. segments.");
        }

        Directory = Path.Combine(parts);
    }

    /// <summary>
    /// Gets the normalized relative directory or null at the root.
    /// </summary>
    public string? Directory { get; }

    /// <summary>
    /// Gets whether to descend below the selected directory.
    /// </summary>
    public bool Recursive { get; }

    internal string Resolve(string source)
    {
        if (!Path.IsPathFullyQualified(source) || source.Replace('/', '\\').StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new ArgumentException("Specify an absolute local source directory.");
        }

        var root = LocalPhotoRepository.CheckDirectory(source);
        return Directory == null ? root : LocalPhotoRepository.CheckDirectory(Path.Combine(root, Directory));
    }

    /// <summary>
    /// Locks the managed repository and verifies the selected scope before resuming an import.
    /// </summary>
    public IPhotoImportJournal OpenJournal(string root, string source, Guid sourceId, Uri address,
        string? year = null, string? subfolder = null, string? evidence = null, string? collection = null)
    {
        var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
        storage.ValidateSource(source);
        Resolve(source);
        return new LocalPhotoImportJournal(LocalPhotoRepository.CheckDirectory(root),
            LocalPhotoRepository.CheckDirectory(source), sourceId, address, this, year, subfolder, evidence, collection);
    }
}
