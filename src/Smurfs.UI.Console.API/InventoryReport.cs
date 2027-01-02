using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

/// <summary>
/// Derives text and complete machine reports from the same placement decisions and occurrence counts.
/// </summary>
internal sealed class InventoryReport(InventoryPhotos options, PhotoReport report, PhotoPlacementPolicy policy)
{
    internal static readonly string[] Columns = (
        "recordType,path,diagnosticTotals,metadata.diagnostics,metadata.severity,metadata.captureDateStatus,fileName,sizeBytes,sha256,duplicateOf,metadata.status,metadata.format,metadata.dateTaken,metadata.originalDateText," +
        "metadata.captureDate,metadata.captureYear,metadata.utcOffset,metadata.width,metadata.height,metadata.cameraMake,metadata.cameraModel," +
        "metadata.orientation,metadata.dateDigitized,metadata.latitude,metadata.longitude,metadata.altitude,suppliedYear,suppliedFolder,dateEvidence," +
        "accepted.year,accepted.dateTaken,accepted.captureDate,accepted.utcOffset,accepted.evidence,expectedFolder,registeredPath,suggestedDestination," +
        "action,embeddedYearConflict,catalogYearConflict,catalogFolderConflict,invalidEmbeddedDate,collision,localStatus,repository.status," +
        "repository.photoAssetId,repository.sourceRecorded,repository.relocationPending,repository.expectedFolder,repository.destinationCollision," +
        "message,source,collectionName,directory,recursive,scannedDirectories," +
        "skippedDirectories,catalogChecked,physicalChecked,provenanceChecked,files,totalBytes,uniqueFiles,recognized,unsupported,metadataProblems," +
        "duplicateGroups,duplicateFiles,duplicateBytes,repository.sourceId,repository.registeredAssets,repository.registeredFiles," +
        "repository.recordedSources,repository.newSources,repository.proposedAssets,repository.destinationCollisions,newOccurrences,repository.sizeMismatches,proposedAssets,additionalBytes,collisions,missing,changed," +
        "embeddedConflicts,catalogConflicts,failures,completed,exitCode").Split(',');

    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);

    private readonly HashSet<string> _proposed = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _diagnostics = [];

    private long _newOccurrences, _additionalBytes, _recognized, _unsupported, _metadataProblems, _collisions, _missing, _changed,
        _embeddedConflicts, _catalogConflicts, _shown, _exceptions;

    private void Count(string key) => _diagnostics[key] = _diagnostics.GetValueOrDefault(key) + 1;

    internal void Begin()
    {
        report.Begin();
        if (report.Text)
        {
            report.Line($"Inventory preview · {Path.Combine(options.Source, options.Directory ?? "")} · {(options.Recursive ? "recursive" : "direct files only")}");
            if (options.SourceId is { } sourceId)
            {
                report.Line($"Source collection {options.CollectionName} {sourceId}");
            }

            report.Line("Read-only snapshot. No photos or catalog records changed. Import must recheck the files.");
            report.Line($"Catalog {Check(options.Repository)} · provenance {Check(options.SourceId != null)} · physical repository {Check(options.RepositoryRoot != null)}");
            if (options.Year != null || options.Subfolder != null || options.DateEvidence != null)
            {
                report.Line($"Supplied year {options.Year ?? "none"} · folder {options.Subfolder ?? "none"} · evidence {options.DateEvidence ?? "none"}");
            }
        }
    }

    internal void Problem(string path, string message)
    {
        if (!report.Text)
        {
            _problems[path] = message;
        }
        else
        {
            report.Line($"Error · {JsonSerializer.Serialize(path)} · {message}");
        }
    }

    internal void File(InventoryEntry row)
    {
        var source = row.Metadata;
        var recognized = source.Status is "read" or "partial";
        var known = row.Repository?.PhotoAssetId != null;
        var decision = recognized || known ? row.Decision : null;
        var evidenceDecision = decision ?? policy.Decide(source);
        var embedded = evidenceDecision.EmbeddedYearConflict;
        var catalogYear = decision?.CatalogYearConflict == true;
        var catalogFolder = decision?.CatalogFolderConflict == true;
        var invalid = evidenceDecision.InvalidEmbeddedDate;
        var problem = row.LocalStatus is "missing" or "mismatch" || row.Repository?.Status == "sizeMismatch" ||
            source.Status is "unreadable" or "readError";
        var action = problem ? "review" : known ? "keep registered path" :
            row.SuggestedDestination == null ? "skip" : row.DuplicateOf != null ? "reuse proposed original" : "propose copy";
        var warnings = new List<string>();
        if (options.SourceId.HasValue && (row.Repository?.SourceRecorded == false || row.Repository?.Status == "new"))
        {
            _newOccurrences++;
        }

        if (recognized)
        {
            _recognized++;
        }

        if (source.Status == "unsupported")
        {
            _unsupported++;
        }
        else if (source.Severity is "warning" or "error")
        {
            _metadataProblems++;
        }

        if (recognized)
        {
            Count("date." + source.CaptureDateStatus);
            if (decision?.ExpectedFolder?.StartsWith("Photos/UnknownYear", StringComparison.Ordinal) == true)
            {
                Count("unknownDestination");
            }
        }

        if (source.Severity != "none")
        {
            Count("files." + source.Severity);
        }

        foreach (var item in source.Diagnostics)
        {
            Count("findings." + item.Code);
            if (options.Show is "metadata" or "all" || item.Severity != "information")
            {
                warnings.Add($"{item.Severity} {item.Origin} {item.Message}");
            }
        }

        if (source.Status != "read" && (source.Severity != "information" || options.Show != null))
        {
            warnings.Add(source.Status);
        }

        if (row.LocalStatus == "missing")
        {
            _missing++;
            warnings.Add("missing original");
        }

        if (row.LocalStatus == "mismatch" || row.Repository?.Status == "sizeMismatch")
        {
            _changed++;
            warnings.Add("size or hash mismatch");
        }

        if (embedded)
        {
            _embeddedConflicts++;
            warnings.Add("embedded year conflict");
        }

        if (catalogYear || catalogFolder)
        {
            _catalogConflicts++;
            if (catalogYear)
            {
                warnings.Add("catalog year conflict");
            }

            if (catalogFolder)
            {
                warnings.Add("catalog folder conflict");
            }
        }

        if (known && decision == null)
        {
            warnings.Add("accepted placement unavailable");
        }

        if (invalid)
        {
            warnings.Add("invalid embedded date");
        }

        if (row.Repository?.RelocationPending == true)
        {
            warnings.Add($"relocation pending to {row.Repository.ExpectedFolder}");
        }

        if (row.Collision)
        {
            warnings.Add("filename collision");
        }

        if (row.DuplicateOf != null)
        {
            warnings.Add($"duplicate of {row.DuplicateOf}");
        }

        if (!known && row.SuggestedDestination != null && row.Sha256 != null && _proposed.Add(row.Sha256))
        {
            _additionalBytes += row.SizeBytes;
            if (row.Collision)
            {
                _collisions++;
            }
        }

        if (_problems.Remove(row.Path, out var diagnostic))
        {
            warnings.Add(diagnostic);
        }

        var message = string.Join(", ", warnings);
        if (!report.Text)
        {
            report.Record("file", row, new
            {
                suppliedYear = options.Year,
                suppliedFolder = options.Subfolder,
                options.DateEvidence,
                decision?.Accepted,
                decision?.ExpectedFolder,
                decision?.RegisteredPath,
                action,
                embeddedYearConflict = embedded,
                catalogYearConflict = known ? decision?.CatalogYearConflict : null,
                catalogFolderConflict = known ? decision?.CatalogFolderConflict : null,
                invalidEmbeddedDate = invalid,
                message
            });
            return;
        }

        var display = options.Show switch
        {
            "all" => true,
            "errors" => problem,
            "duplicates" => row.DuplicateOf != null,
            "metadata" => source.Diagnostics.Count > 0,
            "warnings" => source.Severity == "warning" || embedded || catalogYear || catalogFolder || invalid,
            "conflicts" => embedded || catalogYear || catalogFolder || row.Collision,
            _ => warnings.Count > 0
        };
        if (display)
        {
            _exceptions++;
            if (options.Show != null || _shown < 12)
            {
                _shown++;
                var evidence = source.OriginalDateText ?? source.DateTaken?.ToString("O") ?? source.CaptureYear?.ToString();
                var accepted = decision?.Accepted;
                var date = accepted?.DateTaken?.ToString("O") ?? accepted?.Year?.ToString() ??
                    (accepted?.CaptureDate == null ? "unknown" : JsonSerializer.Serialize(accepted.CaptureDate));
                report.Line($"{row.Path} · {message} · embedded {evidence ?? "unknown"} · accepted {date} · {action} {row.SuggestedDestination ?? decision?.RegisteredPath}");
            }
        }
    }

    internal void Finish(InventorySummary summary, FileSystemPhotoInventorySource scan, int exitCode)
    {
        var catalog = summary.Repository;
        if (!report.Text)
        {
            foreach (var (path, message) in _problems)
            {
                report.Record("error", new { path, message });
            }

            report.Record("summary", summary, new
            {
                options.Source,
                options.CollectionName,
                options.Directory,
                options.Recursive,
                suppliedYear = options.Year,
                suppliedFolder = options.Subfolder,
                options.DateEvidence,
                scan.ScannedDirectories,
                scan.SkippedDirectories,
                catalogChecked = catalog != null,
                physicalChecked = options.RepositoryRoot != null,
                provenanceChecked = options.SourceId != null,
                newOccurrences = options.SourceId.HasValue ? _newOccurrences : (long?) null,
                recognized = _recognized,
                unsupported = _unsupported,
                metadataProblems = _metadataProblems,
                diagnosticTotals = _diagnostics,
                proposedAssets = _proposed.Count,
                additionalBytes = _additionalBytes,
                collisions = _collisions,
                missing = options.RepositoryRoot != null && catalog != null ? _missing : (long?) null,
                changed = options.RepositoryRoot != null && catalog != null ? _changed : (long?) null,
                embeddedConflicts = _embeddedConflicts,
                catalogConflicts = catalog == null ? (long?) null : _catalogConflicts,
                completed = exitCode == 0,
                exitCode
            });
            return;
        }

        if (_exceptions > _shown)
        {
            report.Line($"{_exceptions - _shown} more findings. Use --show all or export CSV or JSON for every file.");
        }

        if (summary.Files == 0)
        {
            report.Line(summary.Failures == 0 ? "No files selected." : "No files could be listed.");
        }

        report.Line($"Directories scanned {scan.ScannedDirectories} · skipped {scan.SkippedDirectories}");
        report.Line($"Files {summary.Files} · {PhotoReport.Size(summary.TotalBytes)} · images {_recognized} · unsupported {_unsupported} · metadata problems {_metadataProblems}");
        foreach (var pair in _diagnostics.OrderBy(x => x.Key))
        {
            report.Line($"{pair.Key} · {pair.Value}");
        }

        report.Line($"Distinct hashes {summary.UniqueFiles} · duplicate groups {summary.DuplicateGroups} · extra files {summary.DuplicateFiles} · duplicate storage {PhotoReport.Size(summary.DuplicateBytes)}");
        report.Line($"Proposed assets {_proposed.Count} · estimated additional storage {PhotoReport.Size(_additionalBytes)} · filename collisions {_collisions}");
        report.Line($"Embedded year conflicts {_embeddedConflicts}");
        if (catalog != null)
        {
            report.Line($"Registered assets {catalog.RegisteredAssets} · matching files {catalog.RegisteredFiles} · catalog conflicts {_catalogConflicts} · size mismatches {catalog.SizeMismatches}");
            if (catalog.SourceId.HasValue)
            {
                report.Line($"Recorded occurrences {catalog.RecordedSources} · new occurrences {_newOccurrences} ({catalog.NewSources} for registered assets)");
            }

            if (options.RepositoryRoot != null)
            {
                report.Line($"Missing originals {_missing} · changed originals {_changed}");
            }
        }

        report.Line(exitCode == 0 ? "Inventory complete." : $"Incomplete inventory · {summary.Failures} errors. Review diagnostics and scan again.");
    }

    private static string Check(bool enabled) => enabled ? "checked" : "unchecked";
}
