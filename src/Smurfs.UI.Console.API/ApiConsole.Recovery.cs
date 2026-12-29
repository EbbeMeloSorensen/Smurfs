using System.Net;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal sealed partial class ApiConsole
{
    internal static async Task<int> InspectRecoveryAsync(InspectRecovery options, TextWriter output, TextWriter error,
        Func<PhotoRecovery, Task<int>> verify)
    {
        PhotoRecovery state;
        try
        {
            var root = Program.ResolveRoot(options.RepositoryRoot);
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            {
                error.WriteLine("Specify an absolute --repository-root or configure a repository.");
                return (int) PhotoExit.Usage;
            }

            output.WriteLine($"Local repository {root}");
            state = PhotoRecovery.Inspect(root);
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or FormatException)
        {
            error.WriteLine($"Corrupt or blocked recovery state. {exception.Message} Preserve all files for review.");
            return (int) PhotoExit.RecoveryRequired;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Unable to inspect repository. {exception.Message} Verify local access.");
            return (int) PhotoExit.Failure;
        }

        output.WriteLine($"Repository ID {state.RepositoryId?.ToString() ?? "unpaired"}");
        if (state.Active)
        {
            output.WriteLine("Active writer. Findings are provisional. Wait for the writer to finish and inspect again.");
        }
        else if (state.Relocation is { } relocation)
        {
            var header = relocation.Batch;
            output.WriteLine($"Batch {header.Id} · relocate-photos · API {header.Endpoint}");
            output.WriteLine($"Started {header.Started:O} · updated {header.Updated:O}");
            output.WriteLine($"Original count {header.StartingCount} · last confirmed {header.Confirmed} of {header.PassCount}. Preview to refresh the selection.");
            if (relocation.Pending is { } item)
            {
                var old = item.Original;
                var storage = new LocalPhotoRepository(header.Root, new Sha256PhotoChecksumCalculator());
                output.WriteLine($"Asset {old.AssetId} · photo {old.PhotoId} · version {old.ArchiveId} · stage {item.Stage}");
                void Describe(string label, string path)
                {
                    try
                    {
                        output.WriteLine($"{label} {path} · {storage.Verify(path, old.FileSize, old.FileHash)}");
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        error.WriteLine($"{label} {path} · unable to verify. {exception.Message}");
                    }
                }

                Describe("Previous", old.RelativePath);
                Describe("Intended", item.Destination);
            }
        }
        else if (state.Batch is { } batch)
        {
            var scope = batch.Scope;
            output.WriteLine($"Batch {batch.Id} · {batch.Operation} · API {scope.Endpoint}");
            output.WriteLine($"Started {batch.Started:O} · updated {batch.Updated:O}");
            output.WriteLine($"Source {scope.SourceId} · {scope.Source} · directory {scope.Directory ?? "."} · recursive {scope.Recursive}");
            output.WriteLine($"Year {scope.Year ?? "unspecified"} · subfolder {scope.Subfolder ?? "none"} · evidence {scope.Evidence ?? "none"}");
            output.WriteLine($"Initial files {batch.StartingCount} · last confirmed {batch.Confirmed} of {batch.PassCount} this pass. A fresh scan determines remaining work.");
        }
        else if (!state.Legacy)
        {
            output.WriteLine("Clear. No unfinished batch or checkpoint. Restart any interrupted read-only scan from the beginning.");
        }

        if (state.Pending is { } pending)
        {
            var request = pending.Command;
            output.WriteLine($"Pending operation {request.OperationId} · source {request.SourceId} · {request.OriginalRelativePath}");
            if (state.Batch != null && state.Blocked == null)
            {
                output.WriteLine("Source size and SHA-256 verified.");
            }

            output.WriteLine($"Destination {request.FilePath} · {state.Destination} · publication recorded {pending.Published}");
        }

        if (state.Blocked != null)
        {
            error.WriteLine($"Blocked. {state.Blocked} Preserve all checkpoints.");
        }

        if (options.Online)
        {
            output.WriteLine("Online verification requested. Local findings remain valid if the API is unavailable.");
            var result = await verify(state);
            if (state.Blocked != null || result != 0)
            {
                return state.Blocked != null ? (int) PhotoExit.RecoveryRequired : result;
            }
        }
        else
        {
            output.WriteLine("Offline. Pairing and server receipts are unconfirmed. Use --online to verify.");
            if (state.Blocked != null)
            {
                return (int) PhotoExit.RecoveryRequired;
            }
        }

        if (state.Relocation is { } move)
        {
            var filters = move.Batch.Selection;
            var preview = @".\Smurfs.UI.Console.API.exe relocate-photos --repository-root " + Quote(move.Batch.Root);
            foreach (var (name, value) in new[] { ("asset-id", filters.AssetId?.ToString()), ("from-year", filters.FromYear),
                ("to-year", filters.ToYear), ("from-directory", filters.FromDirectory) })
            {
                if (value != null)
                {
                    preview += $" --{name} {Quote(value)}";
                }
            }

            output.WriteLine("Preview the original filters again. Keep both copies until the catalog and bytes agree.");
            output.WriteLine(preview);
        }

        if (state.Batch != null && !state.Active)
        {
            output.WriteLine("Resumable. Verify the API endpoint and repeat the original selection to reconcile and rescan.");
            output.WriteLine(Retry(state.Batch.Scope));
        }

        return 0;
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''")
            .Replace("\u2018", "\u2018\u2018").Replace("\u2019", "\u2019\u2019")
            .Replace("\u201a", "\u201a\u201a").Replace("\u201b", "\u201b\u201b") + "'";

    private static string Retry(ImportScope scope)
    {
        var command = @".\Smurfs.UI.Console.API.exe import-photos --repository-root " + Quote(scope.Root);
        command += " --source " + Quote(scope.Collection ?? scope.Source);
        if (scope.Collection == null)
        {
            command += " --source-id " + scope.SourceId;
        }

        foreach (var (option, value) in new[] { ("directory", scope.Directory), ("year", scope.Year),
            ("subfolder", scope.Subfolder), ("date-evidence", scope.Evidence) })
        {
            if (value != null)
            {
                command += $" --{option} {Quote(value)}";
            }
        }

        return scope.Recursive ? command + " --recursive" : command;
    }

    internal Task<int> VerifyRecoveryAsync(PhotoRecovery state) => RunAuthenticatedAsync(async () =>
    {
        int Block(string message)
        {
            error.WriteLine($"Blocked. {message} Preserve local state and reconcile before retrying.");
            return (int) PhotoExit.RecoveryRequired;
        }

        var scope = state.Batch?.Scope;
        if ((scope?.Endpoint ?? state.Relocation?.Batch.Endpoint) is { } endpoint && endpoint != address.AbsoluteUri)
        {
            return Block("The configured API differs from the original endpoint.");
        }

        if (state.RepositoryId == null || (await api.GetPhotoPairingAsync()).Repository?.Id != state.RepositoryId)
        {
            return Block("Repository identity does not match the catalog.");
        }

        api.ExpectedRepositoryId = state.RepositoryId;
        output.WriteLine("Online pairing verified.");
        if (state.Active)
        {
            return 0;
        }

        if (state.Relocation is { } relocation)
        {
            var storage = new LocalPhotoRepository(relocation.Batch.Root, new Sha256PhotoChecksumCalculator());
            try
            {
                var result = await relocation.ReconcileAsync(api, storage, CancellationToken.None);
                output.WriteLine(result == null ? "Between assets. No pending switch." :
                    $"Placement {result.Status} · registered bytes verified at {result.CurrentPath}.");
                return 0;
            }
            catch (InvalidDataException exception)
            {
                return Block(exception.Message);
            }
        }

        var sourceId = scope?.SourceId ?? state.Pending?.Command.SourceId;
        if (sourceId.HasValue)
        {
            var collection = (await api.ListPhotoSourcesAsync()).SingleOrDefault(item => item.Id == sourceId);
            if (scope?.Collection != null && !string.Equals(collection?.Name, scope.Collection, StringComparison.OrdinalIgnoreCase))
            {
                return Block("The source collection name or ID changed.");
            }

            if (scope?.Collection != null)
            {
                var binding = PhotoProfile.Load(address).Find(scope.Collection);
                if (binding?.Id != sourceId || binding.Folder != scope.Source)
                {
                    return Block("Local binding differs from the original collection.");
                }
            }

            output.WriteLine($"Collection {sourceId} · {collection?.Name ?? "unnamed"}");
        }

        if (state.Pending?.Command is not { } command)
        {
            output.WriteLine("No individual operation to verify.");
            return 0;
        }

        var receipt = await api.FindPhotoRegistrationAsync(command.OperationId);
        var asset = await api.FindPhotoAssetByHashAsync(command.FileHash!);
        var occupant = await api.FindPhotoAssetByPathAsync(command.FilePath);
        if (asset == null && (receipt != null || occupant != null) ||
            asset != null && (occupant?.Id != asset.Id || asset.FileSize != command.FileSize ||
                receipt != null && receipt.PhotoAssetId != asset.Id))
        {
            return Block("Receipt, asset or destination disagrees with the checkpoint.");
        }

        if (asset != null)
        {
            var occurrences = await api.GetPhotoImportSourcesAsync(asset.Id);
            var occurrence = occurrences.SingleOrDefault(item => item.SourceId == command.SourceId &&
                item.OriginalRelativePath.Replace('\\', '/') == command.OriginalRelativePath.Replace('\\', '/'));
            if (receipt != null && (receipt.OperationId != command.OperationId || receipt.PhotoImportSourceId != occurrence?.Id))
            {
                return Block("The recorded occurrence does not match the receipt.");
            }

            try
            {
                var placement = await api.GetPlacementAsync(asset.Id);
                if (placement.RelativePath != asset.RelativePath || placement.FileSize != asset.FileSize ||
                    placement.FileHash != asset.FileHash || receipt != null && placement.PhotoId != receipt.PhotoId)
                {
                    return Block("The active photo or its placement changed.");
                }

                output.WriteLine($"Asset {asset.Id} · placement {placement.RelativePath} · occurrence {occurrence?.Id.ToString() ?? "not recorded"}");
            }
            catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return Block("No unique active owner for the managed original.");
            }
        }

        output.WriteLine(receipt == null ? "Unconfirmed. No registration receipt found. Retain the checkpoint."
            : $"Committed. Receipt verified for operation {receipt.OperationId}. The local checkpoint still needs reconciliation.");
        return 0;
    });
}
