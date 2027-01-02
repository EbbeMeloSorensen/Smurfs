using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

/// <summary>
/// Separates physical publication from catalog outcomes and identifies recovered registrations within the totals.
/// </summary>
internal sealed class ImportReport(ImportPhotos options, PhotoReport writer, TextWriter error)
{
    internal static readonly string[] Columns = ("recordType,path,metadata.diagnostics,metadata.severity,metadata.captureDateStatus,destination,status,operationId,photoAssetId,copiedOriginal,newPhoto," +
        "sizeBytes,sha256,duplicateOf,embeddedYearConflict,catalogYearConflict,catalogFolderConflict,invalidEmbeddedDate," +
        "accepted.year,accepted.dateTaken,accepted.captureDate,accepted.evidence,expectedFolder,message,source,sourceId,repositoryRoot," +
        "directory,recursive,suppliedYear,suppliedFolder,dateEvidence,scannedDirectories,skippedDirectories,files,processed," +
        "requiredBytes,availableBytes,copied,reused,registered,newPhotos,newProvenance,alreadyRecorded,skipped,overrides," +
        "recovered,failures,pending,completed,exitCode").Split(',');

    private int _processed, _reused, _newPhotos, _newProvenance, _overrides, _recovered, _shown;

    private long? _required, _available;

    internal void Begin(string source, Guid id, string root)
    {
        writer.Begin();
        if (writer.Text)
        {
            writer.Line($"Import {source} ({id}) · directory {options.Directory ?? "."} · recursive {options.Recursive} · repository {root}");
            writer.Line($"Year {options.Year ?? "unspecified"} · subfolder {options.Subfolder ?? "none"} · evidence {options.DateEvidence ?? "none"}");
        }
    }

    internal bool Capacity(long required, long? available)
    {
        _required = required;
        _available = available;
        if (available == null)
        {
            error.WriteLine($"Warning: repository space unknown. Estimated additional bytes {required}.");
        }

        return available == null || available >= required;
    }

    internal void Problem(string path, string message)
    {
        error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}");
        if (writer.Text)
        {
            writer.Line($"Error · {path} · {message}");
        }
        else
        {
            writer.Record("error", new { path, message });
        }
    }

    internal void File(PhotoImportResult result)
    {
        var row = result.Entry!;
        var decision = row.Decision;
        var conflict = decision is { EmbeddedYearConflict: true } or { CatalogYearConflict: true } or { CatalogFolderConflict: true };
        var duplicate = row.DuplicateOf != null || row.Repository?.PhotoAssetId != null;
        _processed++;
        if (_processed % 100 == 0)
        {
            error.WriteLine($"Import · {_processed} files processed.");
        }

        if (result.NewPhoto)
        {
            _newPhotos++;
            if (decision?.EmbeddedYearConflict == true)
            {
                _overrides++;
            }
        }

        if (!result.CopiedOriginal && result.Status is "registered" or "recovered" or "alreadyRecorded")
        {
            _reused++;
        }

        if (result.Status is "registered" or "recovered" && row.Repository?.SourceRecorded != true)
        {
            _newProvenance++;
        }

        if (result.Status == "recovered")
        {
            _recovered++;
        }

        if (!writer.Text)
        {
            writer.Record("file", result, new
            {
                row.Metadata,
                row.SizeBytes,
                row.Sha256,
                row.DuplicateOf,
                decision?.EmbeddedYearConflict,
                decision?.CatalogYearConflict,
                decision?.CatalogFolderConflict,
                decision?.InvalidEmbeddedDate,
                decision?.Accepted,
                decision?.ExpectedFolder
            });
            return;
        }

        var show = options.Show switch
        {
            "all" => true,
            "duplicates" => duplicate,
            "warnings" => conflict || row.Metadata.Severity == "warning",
            "metadata" => row.Metadata.Diagnostics.Count > 0,
            "conflicts" => conflict,
            "errors" => result.Status == "failed",
            _ => (conflict || decision?.InvalidEmbeddedDate == true || result.Status is "failed" or "skipped" or "recovered") && _shown++ < 10
        };
        if (show)
        {
            var reason = decision is { CatalogYearConflict: true } or { CatalogFolderConflict: true }
                ? " · retained catalog placement" : conflict ? " · embedded year conflict" : "";
            foreach (var item in row.Metadata.Diagnostics)
            {
                writer.Line($"{item.Severity} · {item.Origin} · {item.Message}");
            }

            writer.Line($"{result.Path} · {result.Status} · {result.Destination ?? row.Metadata.Status}{reason}");
        }
    }

    internal void Finish(PhotoImportSummary summary, string source, Guid sourceId, string repositoryRoot,
        FileSystemPhotoInventorySource scan, long files, bool pending, int exitCode)
    {
        if (writer.Text)
        {
            writer.Line($"Files {files} · processed {_processed} · directories scanned {scan.ScannedDirectories} · skipped {scan.SkippedDirectories}");
            writer.Line($"Additional bytes estimated {_required?.ToString() ?? "unknown"} · available {_available?.ToString() ?? "unknown"}");
            writer.Line($"Originals copied {summary.Copied} · occurrences reusing originals {_reused} · new photos {_newPhotos} · year overrides {_overrides}");
            writer.Line($"Registrations {summary.Registered} (including {_recovered} recovered) · new provenance {_newProvenance} · already recorded {summary.AlreadyRecorded} · skipped {summary.Skipped} · failures {summary.Failures}");
            writer.Line(exitCode == 0 ? "Import complete." : $"Import stopped. Pending checkpoint {pending}. Use inspect-recovery before retrying.");
        }
        else
        {
            writer.Record("summary", summary, new
            {
                source,
                sourceId,
                repositoryRoot,
                options.Directory,
                options.Recursive,
                suppliedYear = options.Year,
                suppliedFolder = options.Subfolder,
                options.DateEvidence,
                scan.ScannedDirectories,
                scan.SkippedDirectories,
                files,
                processed = _processed,
                requiredBytes = _required,
                availableBytes = _available,
                reused = _reused,
                newPhotos = _newPhotos,
                newProvenance = _newProvenance,
                overrides = _overrides,
                recovered = _recovered,
                pending,
                completed = exitCode == 0,
                exitCode
            });
        }

        writer.Publish();
    }
}
