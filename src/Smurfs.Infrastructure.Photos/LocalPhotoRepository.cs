using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Validates local destinations and publishes verified copies without replacing existing originals.
/// </summary>
public sealed partial class LocalPhotoRepository : IPhotoPublisher, IPhotoIntegritySource, IPhotoRelocationStorage
{
    private readonly string _root;

    private readonly IPhotoChecksumCalculator _checksums;

    /// <summary>
    /// Opens an absolute, existing repository directory without creating any part of it.
    /// </summary>
    public LocalPhotoRepository(string root, IPhotoChecksumCalculator checksums)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || root.Replace('/', '\\').StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new ArgumentException("PhotoRepository:Root must be an absolute local directory.");
        }

        _root = CheckDirectory(root);
        _checksums = checksums;
    }

    /// <summary>
    /// Locks this repository and opens the checkpoint for the same source, collection and API.
    /// </summary>
    public IPhotoImportJournal OpenJournal(string source, Guid sourceId, Uri address)
    {
        ValidateSource(source);
        return new LocalPhotoImportJournal(_root, CheckDirectory(source), sourceId, address);
    }

    /// <summary>
    /// Excludes active imports and refuses to change locations during recovery.
    /// </summary>
    public IDisposable OpenRelocationLease()
    {
        var lease = LocalPhotoImportJournal.AcquireLease(CheckDirectory(_root));
        try
        {
            if (LocalPhotoImportJournal.CheckFile(Path.Combine(_root, ".smurfs-import.json")))
            {
                throw new IOException("Resolve the pending import before relocating originals.");
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void ValidateSource(string source)
    {
        var input = CheckDirectory(source);
        if (Contains(input, _root) || Contains(_root, input))
        {
            throw new ArgumentException("The photo source and repository must be separate, non-overlapping directories.");
        }
    }

    /// <inheritdoc />
    public bool IsOccupied(string relativePath) => Resolve(relativePath) != null;

    /// <inheritdoc />
    public OriginalStatus Verify(string relativePath, long size, string sha256)
    {
        var file = Resolve(relativePath);
        if (file == null)
        {
            return OriginalStatus.Missing;
        }

        using var stream = File.OpenRead(file);
        return stream.Length == size && string.Equals(_checksums.ComputeSha256(stream), sha256, StringComparison.OrdinalIgnoreCase)
            && stream.Length == size ? OriginalStatus.Verified : OriginalStatus.Mismatch;
    }

    /// <inheritdoc />
    public void VerifySource(string source, InventoryEntry entry)
    {
        using var input = OpenSource(source, entry);
        if (input.Length != entry.SizeBytes || _checksums.ComputeSha256(input) != entry.Sha256 ||
            input.Length != entry.SizeBytes)
        {
            throw new IOException("Source verification failed after inventory.");
        }
    }

    private FileStream OpenSource(string source, InventoryEntry entry)
    {
        ValidateSource(source);
        var directory = CheckDirectory(source);
        var path = Path.GetFullPath(entry.Path, directory);
        if (Path.IsPathRooted(entry.Path) || !Contains(directory, path) ||
            Path.GetRelativePath(directory, path) != entry.Path || entry.Sha256 == null)
        {
            throw new ArgumentException("Expected an inventoried source-relative file with a checksum.");
        }

        CheckDirectory(Path.GetDirectoryName(path)!);
        RejectLink(File.GetAttributes(path));
        return File.OpenRead(path);
    }

    /// <inheritdoc />
    public void Publish(string source, InventoryEntry entry, string destination)
    {
        using var input = OpenSource(source, entry);
        PublishVerified(input, entry.SizeBytes, entry.Sha256!, destination);
    }

    /// <inheritdoc />
    public void CopyOriginal(PhotoPlacement original, string destination)
    {
        var path = Resolve(original.RelativePath) ?? throw new IOException("Registered original is missing.");
        using var input = File.OpenRead(path);
        PublishVerified(input, original.FileSize, original.FileHash, destination);
    }

    private void PublishVerified(FileStream input, long size, string hash, string destination)
    {
        if (input.Length != size || IsOccupied(destination))
        {
            throw new IOException("The source size changed or the destination is occupied. Run inventory again.");
        }

        var target = Path.Combine(_root, destination.Replace('\\', '/'));
        var folder = Path.GetDirectoryName(target)!;
        var originals = Path.GetDirectoryName(folder)!;
        Directory.CreateDirectory(originals);
        CheckDirectory(originals);
        Directory.CreateDirectory(folder);
        CheckDirectory(folder);
        var stage = Path.Combine(folder, $".smurfs-{Guid.NewGuid():N}.tmp");
        var pending = false;
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                pending = true;
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
                if (output.Length != size || _checksums.ComputeSha256(output) != hash ||
                    input.Length != size || _checksums.ComputeSha256(input) != hash)
                {
                    throw new IOException("Source changed or staged copy failed SHA-256 verification.");
                }
            }

            CheckDirectory(folder);
            RejectLink(File.GetAttributes(stage));
            if (IsOccupied(destination))
            {
                throw new IOException("Destination became occupied during copying.");
            }

            File.Move(stage, target, overwrite: false);
            pending = false;
        }
        finally
        {
            if (pending)
            {
                CheckDirectory(folder);
                File.Delete(stage);
            }
        }
    }

    /// <inheritdoc />
    public void VisitOriginals(Action<InventoryFile> visit, Action<string, string> report)
    {
        FileSystemPhotoInventorySource.VisitTree(CheckDirectory(_root), file =>
        {
            if (file.Path.Equals(".smurfs-import.json", StringComparison.OrdinalIgnoreCase) ||
                file.Path.Equals(".smurfs-import.lock", StringComparison.OrdinalIgnoreCase) ||
                (file.FileName.StartsWith(".smurfs-", StringComparison.OrdinalIgnoreCase) &&
                 file.FileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            {
                report(file.Path, "Import journal, lock or staging file. Review pending work before checking.");
                return;
            }

            visit(file);
        }, report, rejectAllReparsePoints: true);
    }

    /// <inheritdoc />
    public void ValidateLayout(string relativePath) => ManagedPhotoPath.Validate(relativePath);

    private string? Resolve(string relativePath)
    {
        ValidateLayout(relativePath);
        var parts = relativePath.Replace('\\', '/').Split('/');
        var current = CheckDirectory(_root);
        for (var index = 0; index < parts.Length; index++)
        {
            var next = Path.GetFullPath(Path.Combine(current, parts[index]));
            if (!Contains(_root, next))
            {
                throw new ArgumentException("The destination escapes the photo repository.");
            }

            // The catalog compares paths without case distinctions, including on case-sensitive disks.
            if (!OperatingSystem.IsWindows())
            {
                var matches = Directory.EnumerateFileSystemEntries(current)
                    .Where(entry => string.Equals(Path.GetFileName(entry), parts[index], StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if (matches.Length > 1 || (matches.Length == 1 && matches[0] != next && index < parts.Length - 1))
                {
                    throw new IOException("Ambiguous casing in the physical repository. Reconcile the destination.");
                }

                if (matches.Length == 1)
                {
                    next = matches[0];
                }
            }

            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(next);
            }
            catch (FileNotFoundException)
            {
                return null;
            }

            RejectLink(attributes);
            if (attributes.HasFlag(FileAttributes.Directory) != (index < parts.Length - 1))
            {
                throw new IOException("A file or directory blocks the expected repository layout.");
            }

            current = next;
        }

        return current;
    }

    internal static string CheckDirectory(string path)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        var ancestors = new Stack<DirectoryInfo>();
        for (var node = directory; node != null; node = node.Parent)
        {
            ancestors.Push(node);
        }

        while (ancestors.TryPop(out var folder))
        {
            var attributes = File.GetAttributes(folder.FullName);
            RejectLink(attributes);
            if (!attributes.HasFlag(FileAttributes.Directory))
            {
                throw new IOException("Expected an existing directory for the photo source or repository.");
            }
        }

        return Path.TrimEndingDirectorySeparator(directory.FullName);
    }

    private static void RejectLink(FileAttributes attributes)
    {
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("Photo repository paths cannot cross symbolic links, junctions or other reparse points.");
        }
    }

    private static bool Contains(string parent, string path) =>
        string.Equals(parent, path, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
}
