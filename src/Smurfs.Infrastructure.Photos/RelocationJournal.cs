using System.Net;
using System.Text.Json.Nodes;
using Smurfs.Application.Encyclopedia.Inventory;
using static Smurfs.Infrastructure.Photos.RepositoryOperations;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Preserves original filters and counts independently of the current selection.
/// </summary>
public sealed record RelocationBatch(Guid Id, Guid RepositoryId, string Root, string Endpoint,
    RelocationSelection Selection, DateTimeOffset Started, DateTimeOffset Updated, int StartingCount, int PassCount, int Confirmed);

/// <summary>
/// Records a single intended placement, including the previous path, hash, size, owner and version.
/// </summary>
public sealed record RelocationCheckpoint(Guid BatchId, Guid RepositoryId, PhotoPlacement Original,
    string Destination, RelocationStage Stage);

/// <summary>
/// Loads durable relocation evidence without changing the repository.
/// </summary>
public sealed record RelocationState(RelocationBatch Batch, RelocationCheckpoint? Pending)
{
    internal static RelocationState? ReadState(string root, Guid? id)
    {
        if (Folder(root) is not { } folder)
        {
            return null;
        }

        var path = Path.Combine(folder, RepositoryOperations.Batch);
        var item = Path.Combine(folder, Relocation);
        var document = Read<JsonObject>(path);
        if (document?["Version"]?.ToString() != "2")
        {
            if (LocalPhotoImportJournal.CheckFile(item))
            {
                throw new InvalidDataException("Relocation checkpoint without a matching batch.");
            }

            return null;
        }

        if (LocalPhotoImportJournal.CheckFile(Path.Combine(root, LegacyJournal)) ||
            Directory.EnumerateFileSystemEntries(folder).Any(file => Path.GetFileName(file) is not (Gate or RepositoryOperations.Batch or Relocation)))
        {
            throw new InvalidDataException("Conflicting import or unexpected administrative state during relocation.");
        }

        var record = RepositoryOperations.Read<RelocationJournal.Header>(path);
        if (record?.Data is not { } batch || record.Version != 2 || record.Checksum != Digest(batch) ||
            batch.Id == Guid.Empty || batch.RepositoryId == Guid.Empty || batch.RepositoryId != id || batch.Root != root || batch.Selection == null ||
            !Uri.TryCreate(batch.Endpoint, UriKind.Absolute, out var address) || ImportScope.EndpointFor(address) != batch.Endpoint ||
            batch.Started == default || batch.Updated < batch.Started || batch.StartingCount < 0 ||
            batch.Confirmed < 0 || batch.PassCount < batch.Confirmed)
        {
            throw new InvalidDataException("Invalid relocation batch or repository identity.");
        }

        batch.Selection.Validate();
        var entry = RepositoryOperations.Read<RelocationJournal.Entry>(item);
        if (entry == null)
        {
            return new(batch, null);
        }

        if (entry.Version != 1 || entry.Data is not { Original: { } source } pending || entry.Checksum != Digest(pending) ||
            pending.RepositoryId != id || pending.BatchId != batch.Id || !Enum.IsDefined(pending.Stage) ||
            batch.PassCount == 0 || batch.Selection.AssetId.HasValue && batch.Selection.AssetId != source.AssetId ||
            source.AssetId == Guid.Empty || source.PhotoId == Guid.Empty || source.ArchiveId == Guid.Empty ||
            source.FileSize < 0 || source.FileHash is not { Length: 64 } || !source.FileHash.All(Uri.IsHexDigit) ||
            !ManagedPhotoPath.IsValid(source.RelativePath) || !ManagedPhotoPath.IsValid(pending.Destination) ||
            pending.Destination.Contains('\\') || !pending.Destination.StartsWith(
                ManagedPhotoPath.Folder(source.CaptureYear, source.DesiredSubfolder) + "/", StringComparison.Ordinal) ||
            pending.Destination.Equals(source.RelativePath.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Invalid relocation checkpoint. Preserve both locations.");
        }

        return new(batch, pending);
    }

    /// <summary>
    /// Reconciles the switch from the authoritative current path, even if the durable stage lagged a commit.
    /// </summary>
    public async Task<PhotoRelocationResult?> ReconcileAsync(IPhotoRelocationCatalog catalog,
        IPhotoRelocationStorage storage, CancellationToken token)
    {
        if (Pending is not { } pending)
        {
            return null;
        }

        var old = pending.Original;
        PhotoPlacement live;
        try
        {
            live = await catalog.GetPlacementAsync(old.AssetId, token);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidDataException("The pending asset no longer has one active owner.", exception);
        }

        var committed = live.RelativePath == pending.Destination;
        if (live.PhotoId != old.PhotoId || live.FileHash != old.FileHash || live.FileSize != old.FileSize ||
            !committed && (live.RelativePath != old.RelativePath || pending.Stage >= RelocationStage.Confirmed) ||
            storage.Verify(live.RelativePath, live.FileSize, live.FileHash) != OriginalStatus.Verified)
        {
            throw new InvalidDataException("Registered original or ownership changed unexpectedly. Preserve both paths and investigate.");
        }

        var status = committed ? "committed" : live.ArchiveId != old.ArchiveId ? "superseded" : "uncommitted";
        return new(live.AssetId, live.ArchiveId, status, live.RelativePath, pending.Destination,
            committed ? old.RelativePath : null, false);
    }
}

/// <summary>
/// Owns both writer gates for an applied pass and uses the shared atomic repository state writer.
/// </summary>
public sealed class RelocationJournal : IDisposable
{
    internal Guid BatchId => _batch?.Id ?? throw new InvalidOperationException("No active batch.");

    private readonly IDisposable _lease;

    private readonly string _root;

    private readonly string _header;

    private readonly string _item;

    private readonly Guid _repositoryId;

    private readonly string _endpoint;

    private readonly RelocationSelection _selection;

    private RelocationBatch? _batch;

    /// <summary>
    /// Acquires the writer gates and rejects a different interrupted selection or pending import.
    /// </summary>
    public RelocationJournal(string root, Guid repositoryId, Uri endpoint, RelocationSelection selection)
    {
        _root = LocalPhotoRepository.CheckDirectory(root);
        _repositoryId = repositoryId;
        _endpoint = ImportScope.EndpointFor(endpoint);
        _selection = selection;
        _lease = Lock(_root);
        try
        {
            var folder = Folder(_root)!;
            _header = Path.Combine(folder, Batch);
            _item = Path.Combine(folder, Relocation);
            Previous = Inspect(_root, repositoryId, endpoint, selection);
            _batch = Previous?.Batch;
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Gets the state found under lock before this pass began.
    /// </summary>
    public RelocationState? Previous { get; }

    /// <summary>
    /// Reads the original selection and checks pairing without taking a writer action.
    /// </summary>
    public static RelocationState? Inspect(string root, Guid repositoryId, Uri endpoint, RelocationSelection selection)
    {
        root = LocalPhotoRepository.CheckDirectory(root);
        selection.Validate();
        if (RepositoryMarker.Read(root)?.Id != repositoryId)
        {
            throw new InvalidDataException("Repository identity changed.");
        }

        var state = RelocationState.ReadState(root, repositoryId);
        if (state == null && HasState(root) || state != null &&
            (state.Batch.Selection != selection || state.Batch.Endpoint != ImportScope.EndpointFor(endpoint)))
        {
            throw new InvalidDataException("Pending work belongs to another operation, selection or API. Use inspect-recovery.");
        }

        return state;
    }

    /// <summary>
    /// Starts a freshly selected pass after resolving any previous checkpoint.
    /// </summary>
    public void Begin(int count)
    {
        var now = DateTimeOffset.UtcNow;
        if (Previous?.Pending != null)
        {
            File.Delete(_item);
        }

        Persist(_batch == null ? new(Guid.NewGuid(), _repositoryId, _root, _endpoint, _selection, now, now, count, count, 0)
            : _batch with { Updated = now, PassCount = count, Confirmed = 0 });
    }

    /// <summary>
    /// Flushes the original version and destination before crossing a write boundary.
    /// </summary>
    public void Save(PlannedRelocation plan, RelocationStage stage)
    {
        var batch = _batch ?? throw new InvalidOperationException("No active relocation.");
        var checkpoint = new RelocationCheckpoint(batch.Id, _repositoryId, plan.Original, plan.Destination, stage);
        Write(_item, new Entry(1, checkpoint, Digest(checkpoint)), stage != RelocationStage.Prepared);
    }

    /// <summary>
    /// Advances advisory progress after the catalog and bytes agree.
    /// </summary>
    public void Advance()
    {
        var batch = _batch ?? throw new InvalidOperationException("No active relocation.");
        Persist(batch with { Updated = DateTimeOffset.UtcNow, Confirmed = batch.Confirmed + 1 });
        File.Delete(_item);
    }

    /// <summary>
    /// Closes a pass even when isolated preflight exclusions remain.
    /// </summary>
    public void Finish()
    {
        if (LocalPhotoImportJournal.CheckFile(_item))
        {
            throw new InvalidDataException("Outstanding relocation checkpoint.");
        }

        File.Delete(_header);
    }

    /// <inheritdoc />
    public void Dispose() => _lease.Dispose();

    private void Persist(RelocationBatch batch)
    {
        Write(_header, new Header(2, batch, Digest(batch)), _batch != null);
        _batch = batch;
    }

    internal sealed record Header(int Version, RelocationBatch Data, string Checksum);

    internal sealed record Entry(int Version, RelocationCheckpoint Data, string Checksum);
}
