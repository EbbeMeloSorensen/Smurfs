using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal static partial class PhotoInventoryCommand
{
    private static readonly string[] IntegrityColumns = ("recordType,checkedAt,severity,status,path,expectedPath,removalCandidate,registeredOriginal,additionalCopy," +
        "photoAssetId,sizeBytes,sha256,error,registered,verified,missing,changed,misplaced,duplicates,unregistered," +
        "recoveryArtifacts,failures,errors,warnings,completed,exitCode").Split(',');

    private static readonly string[] RemovalColumns = ("recordType,checkedAt,sourceId,directory,recursive,path,sourcePath,destination," +
        "registeredRoot,coveredByParent,removalRecommended,directFiles,retentionReasons,recommendedDirectories,coveredFiles,individualFiles,managedPath,sizeBytes,status,reason,error,files,eligible,retained,eligibleDuplicates,potentialSavingsBytes,changed," +
        "notImported,scannedDirectories,skippedDirectories,eligibleDirectories,emptyDirectories,failures,backupReminder,completed,exitCode").Split(',');

    private const string Backup = "Point-in-time assessment only. Verify an independent backup and recheck before any manual removal.";

    internal static int Check(string root, IReadOnlyList<PhotoIntegrityAsset> manifest, TextWriter output, bool adopting = false,
        CheckPhotos? options = null, TextWriter? error = null)
    {
        options ??= new CheckPhotos { Format = "json" };
        return Review(options, output, error ?? TextWriter.Null, IntegrityColumns, root, null, (writer, progress, token) =>
        {
            var checkedAt = DateTimeOffset.UtcNow;
            var checksums = new Sha256PhotoChecksumCalculator();
            var check = new PhotoIntegrityCheck(RepositoryMarker.Originals(root, checksums, adopting), checksums, progress);
            var shown = 0;
            if (writer.Text)
            {
                writer.Line($"Repository {root} · {checkedAt:O} · read-only");
            }

            var summary = check.Run(manifest, finding =>
            {
                token.ThrowIfCancellationRequested();
                if (!writer.Text)
                {
                    writer.Record("finding", finding, new
                    {
                        checkedAt,
                        registeredOriginal = finding.ExpectedPath ?? (finding.Status == "verified" ? finding.Path : null),
                        additionalCopy = finding.Status == "duplicate" ? finding.Path : null
                    });
                    return;
                }

                var show = options.Show switch
                {
                    "all" => true,
                    "duplicates" => finding.Status is "duplicate" or "misplaced",
                    "errors" => finding.Severity == "error",
                    _ => finding.Status != "verified" && shown++ < 10
                };
                if (show)
                {
                    if (finding.Status is "duplicate" or "misplaced")
                    {
                        writer.Line($"{finding.Severity} · {finding.Status}");
                        writer.Line($"Registered original — KEEP · {finding.ExpectedPath}");
                        var role = finding.RemovalCandidate ? "REMOVAL CANDIDATE after independent backup verification" : "KEEP for review";
                        writer.Line($"Additional copy — {role} · {finding.Path} · {PhotoReport.Size(finding.SizeBytes)}");
                        return;
                    }

                    var expected = finding.ExpectedPath == null ? "" : $" · registered {finding.ExpectedPath}";
                    var action = finding.RemovalCandidate ? " · manual removal candidate after backup verification" : "";
                    writer.Line($"{finding.Severity} · {finding.Status} · {finding.Path}{expected}{action} {finding.Error}");
                }
            });
            var exitCode = summary.Errors > 0 || adopting && summary.Warnings > 0 ? 1 : 0;
            if (writer.Text)
            {
                if (shown > 10)
                {
                    writer.Line($"Showing 10 of {shown} exceptions. Use --show all for details.");
                }

                writer.Line($"Registered {summary.Registered} · verified {summary.Verified} · missing {summary.Missing} · changed {summary.Changed} · misplaced {summary.Misplaced}");
                writer.Line($"Duplicates {summary.Duplicates} · unregistered {summary.Unregistered} · recovery artifacts {summary.RecoveryArtifacts}");
                writer.Line($"Errors {summary.Errors} · warnings {summary.Warnings} · no files changed");
            }
            else
            {
                writer.Record("summary", summary, new { checkedAt, completed = summary.Failures == 0, exitCode });
            }

            return exitCode;
        });
    }

    internal static int Assess(string source, Guid sourceId, string root, IReadOnlyList<CleanupOriginal> manifest,
        TextWriter output, TextWriter error, ListRemovablePhotos options) =>
        Review(options, output, error, RemovalColumns, root, source, (writer, progress, token) =>
        {
            var checkedAt = DateTimeOffset.UtcNow;
            var result = LocalPhotoCleanup.Scan(source, root, manifest, (path, message) => error.WriteLine($"{path}: {message}"),
                options.Selection, progress);
            var summary = result.Summary;
            var exitCode = summary.Failures == 0 ? 0 : 1;
            var covered = new HashSet<string>(StringComparer.Ordinal);
            var recommended = 0;
            var coveredFiles = 0;
            static string Parent(string path) => Path.GetDirectoryName(path) is { Length: > 0 } dir ? dir : ".";
            var groups = result.Findings.ToLookup(file => Parent(file.Path), StringComparer.Ordinal);
            var skippedDirectories = result.Directories[0].SkippedDirectories;
            var eligibleDirectories = result.Directories.Count(row => row.Status == "eligible");
            var emptyDirectories = result.Directories.Count(row => row.Status == "empty");
            if (writer.Text)
            {
                writer.Line($"Source {source} ({sourceId}) · directory {options.Directory ?? "."} · recursive {options.Recursive} · {checkedAt:O}");
                writer.Line(Backup);
                writer.Line(exitCode == 0 ? "Assessment complete for requested selection. Keep the registered source root." :
                    "Assessment incomplete. No removal recommendations. Resolve failures and repeat.");
            }
            else
            {
                error.WriteLine(Backup);
            }

            foreach (var file in result.Findings)
            {
                token.ThrowIfCancellationRequested();
                var sourcePath = Path.GetFullPath(file.Path, source);
                var managedPath = file.Destination == null ? null : Path.GetFullPath(file.Destination, root);
                if (!writer.Text)
                {
                    writer.Record("file", file, new { checkedAt, sourceId, sourcePath, managedPath, reason = file.Status });
                }
                else if (options.Show switch
                {
                    "eligible" => file.Status == "eligible",
                    "retained" => file.Status != "eligible",
                    "errors" => file.Failed,
                    "all" => true,
                    _ => false
                })
                {
                    writer.Line($"{file.Status} · {sourcePath} · {PhotoReport.Size(file.SizeBytes)} · {managedPath ?? "no verified destination"}");
                }
            }

            foreach (var folder in result.Directories)
            {
                token.ThrowIfCancellationRequested();
                var sourcePath = Path.GetFullPath(folder.Path, source);
                var registeredRoot = folder.Path == ".";
                var coveredByParent = !registeredRoot && covered.Contains(Parent(folder.Path));
                var removalRecommended = exitCode == 0 && !registeredRoot && !coveredByParent &&
                    folder.Status is "eligible" or "empty";
                if (removalRecommended || coveredByParent)
                {
                    covered.Add(folder.Path);
                }

                if (removalRecommended)
                {
                    recommended++;
                    coveredFiles += folder.Files;
                }

                var direct = groups[folder.Path].ToArray();
                var reasons = direct.Where(file => file.Status != "eligible").GroupBy(file => file.Status)
                    .ToDictionary(group => group.Key, group => group.Count());
                var directEligible = direct.Where(file => file.Status == "eligible").ToArray();
                if (!writer.Text)
                {
                    writer.Record("directory", folder, new
                    {
                        checkedAt,
                        sourceId,
                        sourcePath,
                        registeredRoot,
                        coveredByParent,
                        removalRecommended,
                        directFiles = direct.Length,
                        retentionReasons = reasons
                    });
                }
                else if (options.Show is null or "removable-directories")
                {
                    if (removalRecommended)
                    {
                        writer.Line($"Complete directory ({folder.Status}) · {sourcePath} · {folder.Files} files · {PhotoReport.Size(folder.PotentialSavingsBytes)}");
                    }

                    if (options.Show == null && !covered.Contains(folder.Path))
                    {
                        if (directEligible.Length > 0 && exitCode == 0)
                        {
                            writer.Line($"Individual files only · {sourcePath} · {directEligible.Length} files · {PhotoReport.Size(directEligible.Sum(file => file.SizeBytes))}");
                        }

                        if (folder.Reason != null)
                        {
                            var details = string.Join(", ", reasons.Select(pair => $"{pair.Key} {pair.Value}"));
                            writer.Line($"Review · {sourcePath} · {folder.Reason} · {details}");
                        }
                    }
                }
                else if (options.Show switch
                {
                    "eligible" => folder.Status == "eligible",
                    "retained" => folder.Status == "retained",
                    "errors" => folder.Status == "retained" && summary.Failures > 0,
                    _ => true
                })
                {
                    var role = registeredRoot ? "keep registered root" : coveredByParent ? "covered by parent" :
                        removalRecommended ? "recommended" : "retain";
                    writer.Line($"Directory {sourcePath} · {folder.Status} {folder.Reason} · {role} · files {folder.Files} · eligible {folder.Eligible} · retained {folder.Retained} · skipped children {folder.SkippedDirectories}");
                }
            }

            var retained = summary.Files - summary.Eligible;
            if (writer.Text)
            {
                writer.Line($"Recommended directories {recommended} · files covered {coveredFiles} · individual files {(exitCode == 0 ? summary.Eligible - coveredFiles : 0)}");
                writer.Line($"Files {summary.Files} · eligible {summary.Eligible} · retained {retained} · potential savings {PhotoReport.Size(summary.PotentialSavingsBytes)}");
                writer.Line($"Directories {result.Directories.Count} · eligible {eligibleDirectories} · empty {emptyDirectories} · skipped {skippedDirectories}");
                writer.Line($"Failures {summary.Failures} · no files changed");
            }
            else
            {
                writer.Record("summary", summary, new
                {
                    checkedAt,
                    sourceId,
                    sourcePath = source,
                    options.Directory,
                    options.Recursive,
                    retained,
                    scannedDirectories = result.Directories.Count,
                    skippedDirectories,
                    recommendedDirectories = recommended,
                    coveredFiles,
                    individualFiles = exitCode == 0 ? summary.Eligible - coveredFiles : 0,
                    eligibleDirectories,
                    emptyDirectories,
                    backupReminder = Backup,
                    completed = exitCode == 0,
                    exitCode
                });
            }

            return exitCode;
        });

    private static int Review(PhotoReportOptions options, TextWriter output, TextWriter error, string[] columns,
        string root, string? source, Func<PhotoReport, Action, CancellationToken, int> run)
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var scanned = 0;
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        void Progress()
        {
            token.ThrowIfCancellationRequested();
            if (++scanned % 100 == 0)
            {
                error.WriteLine($"Review · {scanned} files examined.");
            }
        }

        System.Console.CancelKeyPress += Cancel;
        try
        {
            using var writer = new PhotoReport(options.Format, options.Output, output, columns, root, source);
            writer.Begin();
            var exit = run(writer, Progress, token);
            token.ThrowIfCancellationRequested();
            writer.Publish();
            return exit;
        }
        catch (ArgumentException exception) when (options.Output != null)
        {
            error.WriteLine(exception.Message);
            return (int) PhotoExit.Usage;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            error.WriteLine("Review cancelled. Discard partial results and restart before considering removal.");
            return (int) PhotoExit.Cancelled;
        }
        finally
        {
            System.Console.CancelKeyPress -= Cancel;
        }
    }
}
