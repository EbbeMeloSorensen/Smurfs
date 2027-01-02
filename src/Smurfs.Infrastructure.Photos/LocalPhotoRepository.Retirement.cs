using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

public sealed partial class LocalPhotoRepository
{
    /// <summary>
    /// Retires only the superseded registered file while the relocation journal holds the writer gates.
    /// </summary>
    public async Task<(int Folders, int Years, int Warnings)> RetireAsync(IPhotoRelocationCatalog catalog,
        Guid repositoryId, RelocationJournal journal, PlannedRelocation move, RelocationStage stage,
        Action<string> warning, CancellationToken token)
    {
        var old = move.Original;
        var path = old.RelativePath.Replace('\\', '/');
        var destination = move.Destination;
        ManagedPhotoPath.Validate(path);
        ManagedPhotoPath.Validate(destination);
        if (path.Equals(destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("A spelling correction cannot retire the same file.");
        }

        var parent = Path.GetDirectoryName(Path.Combine(_root, path))!;
        var temp = Path.Combine(parent, $".smurfs-{journal.BatchId:N}-{old.AssetId:N}.tmp");
        async Task ConfirmAsync()
        {
            var live = await catalog.GetPlacementAsync(old.AssetId, token);
            if (live != (old with { RelativePath = destination }) ||
                await catalog.FindPhotoAssetByPathAsync(path, token) != null ||
                RepositoryMarker.Read(_root)?.Id != repositoryId ||
                Verify(destination, old.FileSize, old.FileHash) != OriginalStatus.Verified)
            {
                throw new InvalidDataException("Placement, ownership or destination changed. Keep the checkpoint.");
            }

            token.ThrowIfCancellationRequested();
        }

        void VerifyPrevious(string file)
        {
            RejectLink(File.GetAttributes(file));
            using var input = File.OpenRead(file);
            if (!LocalPhotoCleanup.HasSingleLink(input.SafeFileHandle) || input.Length != old.FileSize ||
                !string.Equals(_checksums.ComputeSha256(input), old.FileHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The previous copy changed or has additional links. Preserve both locations.");
            }
        }

        await ConfirmAsync();
        if (stage < RelocationStage.Removed)
        {
            var file = Resolve(path);
            if (file != null)
            {
                if (stage == RelocationStage.Staged || File.Exists(temp))
                {
                    throw new InvalidDataException("Unexpected file at a retirement path.");
                }

                VerifyPrevious(file);
                journal.Save(move, RelocationStage.Removing);
                File.Move(file, temp, false);
            }
            else if (stage < RelocationStage.Removing)
            {
                throw new InvalidDataException("Previous original missing before retirement.");
            }

            if (File.Exists(temp))
            {
                CheckDirectory(parent);
                VerifyPrevious(temp);
                journal.Save(move, RelocationStage.Staged);
                await ConfirmAsync();
                using var registered = File.OpenRead(Resolve(destination) ?? throw new IOException("Destination disappeared."));
                if (registered.Length != old.FileSize || !string.Equals(_checksums.ComputeSha256(registered), old.FileHash,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("Destination changed during retirement.");
                }

                CheckDirectory(parent);
                VerifyPrevious(temp);
                File.Delete(temp);
            }
            else if (stage != RelocationStage.Staged)
            {
                throw new InvalidDataException("Missing retirement evidence.");
            }

            journal.Save(move, RelocationStage.Removed);
        }

        var folders = 0;
        var years = 0;
        for (var depth = path.Split('/').Length - 1; depth >= 2; depth--)
        {
            try
            {
                if (Directory.Exists(parent))
                {
                    CheckDirectory(parent);
                    if (Directory.EnumerateFileSystemEntries(parent).Any())
                    {
                        break;
                    }

                    Directory.Delete(parent, false);
                    if (depth == 3)
                    {
                        folders++;
                    }
                    else
                    {
                        years++;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warning($"Empty directory retained at {parent}. {ex.Message}");
                return (folders, years, 1);
            }

            parent = Path.GetDirectoryName(parent)!;
        }

        return (folders, years, 0);
    }
}
