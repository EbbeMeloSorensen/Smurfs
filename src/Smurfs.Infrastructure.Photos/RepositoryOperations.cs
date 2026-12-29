using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Describes the original import selection without authentication material.
/// </summary>
public sealed record ImportScope(Guid RepositoryId, string Root, string Endpoint, Guid SourceId, string Source,
    string? Directory, bool Recursive, string? Year, string? Subfolder, string? Evidence, string? Collection)
{
    internal static string EndpointFor(Uri address)
    {
        if (!address.IsAbsoluteUri || address.Scheme is not ("http" or "https") ||
            address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
        {
            throw new InvalidDataException("Use an HTTP(S) API address without embedded credentials, query or fragment.");
        }

        return address.AbsoluteUri;
    }

    internal string LegacyDigest()
    {
        var original = RepositoryOperations.Digest(new { root = Root, source = Source, sourceId = SourceId, endpoint = Endpoint });
        return Directory == null && Recursive ? original : RepositoryOperations.Digest(new { original, Directory, Recursive });
    }

    internal void Validate()
    {
        if (RepositoryId == Guid.Empty || SourceId == Guid.Empty || !Path.IsPathFullyQualified(Root) ||
            !Path.IsPathFullyQualified(Source) || !Uri.TryCreate(Endpoint, UriKind.Absolute, out var address) ||
            EndpointFor(address) != Endpoint || new PhotoSourceSelection(Directory, Recursive).Directory != Directory)
        {
            throw new InvalidDataException("Invalid import selection.");
        }

        _ = new PhotoPlacementPolicy(Year == null ? null : PhotoPlacementPolicy.ParseYear(Year), Subfolder, Evidence);
    }
}

/// <summary>
/// Stores advisory progress for the latest pass and the original starting count across restarts.
/// </summary>
public sealed record PhotoBatch(Guid Id, string Operation, ImportScope Scope, DateTimeOffset Started,
    DateTimeOffset Updated, int StartingCount, int PassCount, int Confirmed);

internal static class RepositoryOperations
{
    internal const string Admin = ".smurfs";

    internal const string LegacyJournal = ".smurfs-import.json";

    internal const string LegacyLock = ".smurfs-import.lock";

    internal const string Gate = "repository.lock";

    internal const string Batch = "batch.json";

    internal const string Import = "import.json";

    internal const string Relocation = "relocation.json";

    internal static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    internal static string Digest<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    internal static string? Folder(string root, bool create = false)
    {
        var path = Path.Combine(LocalPhotoRepository.CheckDirectory(root), Admin);
        try
        {
            return LocalPhotoRepository.CheckDirectory(path);
        }
        catch (FileNotFoundException)
        {
            if (!create)
            {
                return null;
            }

            Directory.CreateDirectory(path);
            return LocalPhotoRepository.CheckDirectory(path);
        }
    }

    internal static bool HasState(string root)
    {
        if (LocalPhotoImportJournal.CheckFile(Path.Combine(root, LegacyJournal)))
        {
            return true;
        }

        return Folder(root) is { } folder && Directory.EnumerateFileSystemEntries(folder)
            .Any(path => Path.GetFileName(path) != Gate);
    }

    internal static IDisposable Lock(string root, bool setup = false)
    {
        // Acquire the old gate first so clients on either side of the upgrade exclude one another.
        var bridge = OpenGate(Path.Combine(root, LegacyLock));
        try
        {
            var legacy = LocalPhotoImportJournal.CheckFile(Path.Combine(root, LegacyJournal));
            if (legacy && Folder(root) is { } existing && LocalPhotoImportJournal.CheckFile(Path.Combine(existing, Import)))
            {
                throw new InvalidDataException("Conflicting legacy and current import checkpoints. Preserve both for review.");
            }

            if (setup && Folder(root) == null)
            {
                return bridge;
            }

            var folder = Folder(root, true)!;
            var gate = OpenGate(Path.Combine(folder, Gate));
            return new WriterLease(bridge, gate);
        }
        catch
        {
            bridge.Dispose();
            throw;
        }
    }

    private static FileStream OpenGate(string path)
    {
        if (LocalPhotoImportJournal.CheckFile(path) && new FileInfo(path).Length != 0)
        {
            throw new IOException("Unexpected data at the writer lock path. Preserve it for review.");
        }

        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException exception)
        {
            throw new IOException("Cannot lock the repository. Check for another running import or relocation.", exception);
        }
    }

    private sealed class WriterLease(FileStream bridge, FileStream gate) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                gate.Dispose();
            }
            finally
            {
                bridge.Dispose();
            }
        }
    }

    internal static void Write<T>(string path, T value, bool replace)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(output, value);
                output.Flush(flushToDisk: true);
            }

            LocalPhotoImportJournal.CheckFile(path);
            File.Move(temporary, path, replace);
            created = false;
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }

    internal static T? Read<T>(string path) where T : class
    {
        if (!LocalPhotoImportJournal.CheckFile(path))
        {
            return null;
        }

        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(input, Json) ?? throw new InvalidDataException("Empty recovery record.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Unreadable {Path.GetFileName(path)}. Preserve it for reconciliation.", exception);
        }
    }

    internal static PhotoBatch? ReadBatch(string folder)
    {
        var record = Read<BatchRecord>(Path.Combine(folder, Batch));
        if (record == null)
        {
            return null;
        }

        var batch = record.Data;
        if (record.Version != 1 || batch?.Scope == null || record.Checksum != Digest(batch) ||
            batch.Id == Guid.Empty || batch.Operation != "import-photos" || batch.Started == default ||
            batch.Updated < batch.Started || batch.StartingCount < 0 || batch.PassCount < 0 ||
            batch.Confirmed < 0 || batch.Confirmed > batch.PassCount)
        {
            throw new InvalidDataException("Invalid batch record. Preserve it for reconciliation.");
        }

        batch.Scope.Validate();
        return batch;
    }

    internal sealed record BatchRecord(int Version, PhotoBatch Data, string Checksum);
}
