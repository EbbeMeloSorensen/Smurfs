using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Describes local evidence only. Inspection takes no writer lease and never creates operational files.
/// </summary>
public sealed record PhotoRecovery(Guid? RepositoryId, bool Active, bool Legacy, PhotoBatch? Batch,
    PendingPhotoImport? Pending, OriginalStatus? Destination, string? Blocked, RelocationState? Relocation = null)
{
    /// <summary>
    /// Checks marker, writer gates, checkpoint consistency and accessible pending bytes.
    /// </summary>
    public static PhotoRecovery Inspect(string directory)
    {
        var root = LocalPhotoRepository.CheckDirectory(directory);
        var marker = RepositoryMarker.Read(root);
        var folder = RepositoryOperations.Folder(root);
        var legacyLock = Path.Combine(root, RepositoryOperations.LegacyLock);
        var gate = folder == null ? null : Path.Combine(folder, RepositoryOperations.Gate);
        if (Busy(legacyLock) || (gate != null && Busy(gate)))
        {
            return new(marker?.Id, true, false, null, null, null, null);
        }

        if (RelocationState.ReadState(root, marker?.Id) is { } relocation)
        {
            var issue = File.Exists(legacyLock) || File.Exists(gate) ? "A leftover writer lock requires review." : null;
            return new(marker?.Id, false, false, null, null, null, issue, relocation);
        }

        var state = LocalPhotoImportJournal.Inspect(root, folder);
        var scope = state.Batch?.Scope;
        string? blocked = null;
        if (scope != null && (scope.RepositoryId != marker?.Id || root != scope.Root))
        {
            blocked = "The original repository identity or root differs. Restore the original association.";
        }

        if (state.Legacy && scope == null)
        {
            blocked = "Legacy journal lacks the original selection. Recover the exact original invocation before retrying.";
        }

        if (File.Exists(legacyLock) || File.Exists(gate))
        {
            blocked = "A leftover lock requires review. Verify that no writer is running.";
        }

        OriginalStatus? destination = null;
        var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
        if (state.Pending?.Command is { } command)
        {
            if (command.OperationId == Guid.Empty || command.SourceId == Guid.Empty ||
                string.IsNullOrWhiteSpace(command.OriginalRelativePath) || command.FileSize is not >= 0 ||
                command.FileHash is not { Length: 64 } || !command.FileHash.All(Uri.IsHexDigit) ||
                !ManagedPhotoPath.IsValid(command.FilePath))
            {
                throw new InvalidDataException("Invalid checkpoint request. Preserve the journal for review.");
            }

            destination = storage.Verify(command.FilePath, command.FileSize.Value, command.FileHash);
            var parent = Path.GetDirectoryName(Path.Combine(root, command.FilePath.Replace('/', Path.DirectorySeparatorChar)))!;
            if (Directory.Exists(parent) && Directory.EnumerateFiles(LocalPhotoRepository.CheckDirectory(parent), ".smurfs-*.tmp").Any())
            {
                blocked = "An abandoned staging file requires review in the pending destination directory.";
            }

            if (destination == OriginalStatus.Mismatch || (state.Pending.Published && destination == OriginalStatus.Missing))
            {
                blocked = "The intended original is missing or changed. Reconcile verified copies before continuing.";
            }
        }

        if (scope != null && blocked == null)
        {
            try
            {
                var selection = new PhotoSourceSelection(scope.Directory, scope.Recursive);
                var selected = selection.Resolve(scope.Source);
                storage.ValidateSource(scope.Source);
                if (state.Pending?.Command is { } request)
                {
                    var path = request.OriginalRelativePath.Replace('/', Path.DirectorySeparatorChar);
                    var relative = Path.GetRelativePath(selected, Path.GetFullPath(path, scope.Source));
                    if (Path.IsPathRooted(relative) || relative == ".." ||
                        relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                        (!scope.Recursive && Path.GetFileName(relative) != relative))
                    {
                        throw new InvalidDataException("The pending source is outside the saved selection.");
                    }

                    storage.VerifySource(scope.Source, new InventoryEntry(path, Path.GetFileName(path), request.FileSize!.Value,
                        new PhotoMetadata("read"), request.FileHash, null, request.FilePath));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                blocked = "The original source is inaccessible or changed. Verify the source and restore the original selection.";
            }
        }

        return new(marker?.Id, false, state.Legacy, state.Batch, state.Pending, destination, blocked);
    }

    private static bool Busy(string path)
    {
        if (!LocalPhotoImportJournal.CheckFile(path))
        {
            return false;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length != 0)
            {
                throw new InvalidDataException("Unexpected contents in the repository lock.");
            }

            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }
}
