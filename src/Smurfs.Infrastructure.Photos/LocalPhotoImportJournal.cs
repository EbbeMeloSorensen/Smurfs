using Smurfs.Application.Encyclopedia.Inventory;
using static Smurfs.Infrastructure.Photos.RepositoryOperations;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Holds both writer gates and preserves a legacy checkpoint in place until its receipt is confirmed.
/// </summary>
internal sealed class LocalPhotoImportJournal : IPhotoImportJournal
{
    private readonly IDisposable _lease;

    private readonly string _folder;

    private readonly string _path;

    private readonly ImportScope _scope;

    private bool _legacy;

    private PhotoBatch? _batch;

    internal LocalPhotoImportJournal(string root, string source, Guid sourceId, Uri address, PhotoSourceSelection? selection = null,
        string? year = null, string? subfolder = null, string? evidence = null, string? collection = null)
    {
        _lease = Lock(root);
        try
        {
            _folder = Folder(root)!;
            var marker = RepositoryMarker.Read(root) ?? throw new InvalidDataException("A paired repository is required.");
            _scope = new ImportScope(marker.Id, root, ImportScope.EndpointFor(address), sourceId, source,
                selection?.Directory, selection?.Recursive ?? true, year, subfolder, evidence, collection);
            _scope.Validate();
            var state = Inspect(root, _folder);
            _batch = state.Batch;
            _legacy = state.Legacy;
            _path = Path.Combine(_folder, Import);
            Pending = state.Pending;
            if ((_batch != null && _batch.Scope != _scope) ||
                (_legacy && (state.Scope != _scope.LegacyDigest() || year != null || subfolder != null || evidence != null)) ||
                (Pending != null && Pending.Command.SourceId != sourceId))
            {
                throw new InvalidDataException("Pending import belongs to another source, repository or API. Resume with the original settings, including --directory and --recursive and placement options.");
            }
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public PendingPhotoImport? Pending { get; private set; }

    internal static (PhotoBatch? Batch, PendingPhotoImport? Pending, string? Scope, bool Legacy) Inspect(string root, string? folder)
    {
        var batch = folder == null ? null : ReadBatch(folder);
        var legacy = Read<JournalRecord>(Path.Combine(root, LegacyJournal));
        var current = folder == null ? null : Read<JournalRecord>(Path.Combine(folder, Import));
        if (folder != null && CheckFile(Path.Combine(folder, Relocation)))
        {
            throw new InvalidDataException("Pending relocation.json. Preserve it and review the relocation preview before any write.");
        }

        if (folder != null && Directory.EnumerateFileSystemEntries(folder)
            .Any(path => Path.GetFileName(path) is not (Gate or Batch or Import)))
        {
            throw new InvalidDataException("Unexpected operational file or abandoned stage under .smurfs. Preserve it and review before writing.");
        }

        if (current != null && legacy != null)
        {
            throw new InvalidDataException("Both legacy and current import checkpoints exist. Reconcile them before writing.");
        }

        var record = current ?? legacy;
        if (record != null && (record.Version != (legacy == null ? 2 : 1) || record.Pending?.Command == null ||
            record.Scope is not { Length: 64 } || !record.Scope.All(Uri.IsHexDigit) ||
            record.Checksum != Digest(new { record.Scope, record.Pending }) ||
            (current != null && (batch == null || record.Scope != Digest(new { batch.Id, batch.Scope }))) ||
            (legacy != null && batch != null && record.Scope != batch.Scope.LegacyDigest()) ||
            (batch != null && batch.Scope.SourceId != record.Pending.Command.SourceId)))
        {
            throw new InvalidDataException("Invalid import journal or scope. Preserve it for reconciliation.");
        }

        return (batch, record?.Pending, record?.Scope, legacy != null);
    }

    /// <inheritdoc />
    public void Begin(int count)
    {
        var now = DateTimeOffset.UtcNow;
        Persist(_batch == null ? new PhotoBatch(Guid.NewGuid(), "import-photos", _scope, now, now, count, count, 0)
            : _batch with { Updated = now, PassCount = count, Confirmed = 0 });
    }

    /// <inheritdoc />
    public void Advance()
    {
        var batch = _batch ?? throw new InvalidOperationException("No active batch.");
        Persist(batch with { Updated = DateTimeOffset.UtcNow, Confirmed = batch.Confirmed + 1 });
    }

    private void Persist(PhotoBatch batch)
    {
        Write(Path.Combine(_folder, Batch), new BatchRecord(1, batch, Digest(batch)), _batch != null);
        _batch = batch;
    }

    /// <inheritdoc />
    public void Finish()
    {
        if (Pending != null)
        {
            throw new InvalidOperationException("Resolve the pending photo import first.");
        }

        File.Delete(Path.Combine(_folder, Batch));
        _batch = null;
    }

    /// <inheritdoc />
    public void Save(PendingPhotoImport checkpoint)
    {
        if (Pending != null && (Digest(Pending.Command) != Digest(checkpoint.Command) || !checkpoint.Published))
        {
            throw new InvalidOperationException("Resolve the pending photo import first.");
        }

        var batch = _batch ?? throw new InvalidOperationException("No active batch.");
        var legacy = _legacy;
        var scope = legacy ? _scope.LegacyDigest() : Digest(new { batch.Id, batch.Scope });
        var record = new JournalRecord(legacy ? 1 : 2, scope, checkpoint, Digest(new { Scope = scope, Pending = checkpoint }));
        Write(legacy ? Path.Combine(_scope.Root, LegacyJournal) : _path, record, Pending != null);
        Pending = checkpoint;
    }

    /// <inheritdoc />
    public void Complete()
    {
        var path = _legacy ? Path.Combine(_scope.Root, LegacyJournal) : _path;
        CheckFile(path);
        File.Delete(path);
        _legacy = false;
        Pending = null;
    }

    /// <inheritdoc />
    public void Dispose() => _lease.Dispose();

    internal static IDisposable AcquireLease(string root)
    {
        var lease = Lock(root, setup: !File.Exists(Path.Combine(root, RepositoryMarker.FileName)));
        try
        {
            if (HasState(root))
            {
                throw new IOException("Resolve pending repository work with inspect-recovery before relocation.");
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal static bool CheckFile(string path)
    {
        LocalPhotoRepository.CheckDirectory(Path.GetDirectoryName(path)!);
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new IOException("Import journal and lock paths must be regular local files.");
            }

            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    private sealed record JournalRecord(int Version, string Scope, PendingPhotoImport Pending, string Checksum);
}
