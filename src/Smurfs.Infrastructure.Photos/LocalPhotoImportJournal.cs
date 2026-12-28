using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Holds a repository-wide writer lease and atomically replaces a versioned, checksummed checkpoint.
/// </summary>
internal sealed class LocalPhotoImportJournal : IPhotoImportJournal
{
    private readonly FileStream _lease;

    private readonly string _path;

    private readonly string _scope;

    internal LocalPhotoImportJournal(string root, string source, Guid sourceId, Uri address, PhotoSourceSelection? selection = null)
    {
        // The original journal always represented a recursive scan of the entire source.
        var original = Digest(new { root, source, sourceId, endpoint = address.AbsoluteUri });
        _scope = selection == null || (selection.Directory == null && selection.Recursive)
            ? original : Digest(new { original, selection.Directory, selection.Recursive });
        _path = Path.Combine(root, ".smurfs-import.json");
        _lease = AcquireLease(root);

        try
        {
            if (CheckFile(_path))
            {
                using var input = File.OpenRead(_path);
                var record = JsonSerializer.Deserialize<JournalRecord>(input);
                if (record?.Version != 1 || record.Pending?.Command == null ||
                    record.Checksum != Digest(new { record.Scope, record.Pending }))
                {
                    throw new InvalidDataException("Invalid import journal. Preserve it for reconciliation.");
                }

                if (record.Scope != _scope || record.Pending.Command.SourceId != sourceId)
                {
                    throw new InvalidDataException("Pending import belongs to another source, repository or API. Resume with the original settings, including --directory and --recursive.");
                }

                Pending = record.Pending;
            }
        }
        catch (JsonException exception)
        {
            _lease.Dispose();
            throw new InvalidDataException("Unreadable import journal. Preserve it for reconciliation.", exception);
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public PendingPhotoImport? Pending { get; private set; }

    /// <inheritdoc />
    public void Save(PendingPhotoImport checkpoint)
    {
        if (Pending != null && (Pending.Command.OperationId != checkpoint.Command.OperationId || !checkpoint.Published))
        {
            throw new InvalidOperationException("Resolve the pending photo import first.");
        }

        var record = new JournalRecord(1, _scope, checkpoint, Digest(new { Scope = _scope, Pending = checkpoint }));
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(output, record);
                output.Flush(flushToDisk: true);
            }

            CheckFile(_path);
            File.Move(temporary, _path, overwrite: Pending != null);
            created = false;
            Pending = checkpoint;
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }

    /// <inheritdoc />
    public void Complete()
    {
        CheckFile(_path);
        File.Delete(_path);
        Pending = null;
    }

    /// <inheritdoc />
    public void Dispose() => _lease.Dispose();

    internal static FileStream AcquireLease(string root)
    {
        var gate = Path.Combine(root, ".smurfs-import.lock");
        if (CheckFile(gate) && new FileInfo(gate).Length != 0)
        {
            throw new IOException("An unexpected file occupies the import lock path.");
        }

        try
        {
            return new FileStream(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                FileOptions.DeleteOnClose);
        }
        catch (IOException exception)
        {
            throw new IOException("Cannot lock the repository. Check for another running import or relocation.", exception);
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

    private static string Digest<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private sealed record JournalRecord(int Version, string Scope, PendingPhotoImport Pending, string Checksum);
}
