using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal static partial class PhotoInventoryCommand
{
    private static readonly string[] RelocationColumns = ("recordType,assetId,archiveId,status,currentPath,destination,retainedPath," +
        "copied,bytes,error,apply,selection.assetId,selection.fromYear,selection.toYear,selection.fromDirectory," +
        "startingCount,lastConfirmed,lastPassCount,currentCount,requiredBytes,availableBytes,relocated,copiedBytes," +
        "removed,foldersRemoved,yearsRemoved,cleanupWarnings,remaining,excluded,completed,exitCode").Split(',');

    internal static async Task<int> RelocateAsync(string root, Guid repositoryId, Uri address, RelocatePhotos options,
        IPhotoRelocationCatalog catalog, TextWriter output, TextWriter error, CancellationToken cancellation = default,
        Func<string, long?>? capacity = null)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token = cancel.Token;
        var selection = options.Selection;
        var relocated = 0;
        var recovering = false;
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancel.Cancel();
        }

        void Progress(int count)
        {
            if (count % 100 == 0)
            {
                error.WriteLine($"Relocation · {count} assets examined.");
            }
        }

        System.Console.CancelKeyPress += Cancel;
        try
        {
            selection.Validate();
            using var writer = new PhotoReport(options.Format, options.Output, output, RelocationColumns, root);
            var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
            recovering = true;
            if (!options.Apply && PhotoRecovery.Inspect(root).Active)
            {
                error.WriteLine("A repository writer is active. Wait for it to finish before previewing.");
                return (int) PhotoExit.Failure;
            }

            using var journal = options.Apply ? new RelocationJournal(root, repositoryId, address, selection) : null;
            int removed = 0, foldersRemoved = 0, yearsRemoved = 0, cleanupWarnings = 0;
            async Task RetireAsync(PlannedRelocation move, RelocationStage stage)
            {
                var cleanup = await storage.RetireAsync(catalog, repositoryId, journal!, move, stage, error.WriteLine, CancellationToken.None);
                removed++;
                foldersRemoved += cleanup.Folders;
                yearsRemoved += cleanup.Years;
                cleanupWarnings += cleanup.Warnings;
            }

            var state = journal == null ? RelocationJournal.Inspect(root, repositoryId, address, selection) : journal.Previous;
            var previous = state?.Batch;
            var resolved = state == null ? null : await state.ReconcileAsync(catalog, storage, token);
            recovering = false;
            var plan = await selection.ResolveAsync(catalog, storage, Progress, token, resolved);
            var currentCount = plan.Moves.Count;
            var startingCount = previous?.StartingCount ?? currentCount;
            var excluded = plan.Other.Count(row => row.Status == "excluded");
            var requiredBytes = plan.RequiredBytes;
            var availableBytes = (capacity ?? AvailableBytes)(root);
            long copiedBytes = 0;
            var shown = 0;
            writer.Begin();
            if (writer.Text)
            {
                writer.Line($"{(options.Apply ? "Apply" : "Preview")} · {root} · asset {selection.AssetId?.ToString() ?? "all"} · from {selection.FromDirectory ?? selection.FromYear ?? "any"} · to {selection.ToYear ?? "any"}");
                writer.Line($"Original count {startingCount} · last confirmed {previous?.Confirmed ?? 0} of {previous?.PassCount ?? 0} · currently eligible {currentCount}");
                writer.Line($"Additional storage {PhotoReport.Size(requiredBytes)} · available {PhotoReport.Size(availableBytes)}");
            }

            void Emit(PhotoRelocationResult result, string kind = "asset")
            {
                if (!writer.Text)
                {
                    writer.Record(kind, result);
                }
                else if (result.Error != null || kind == "recovery" ||
                    options.Show == "all" || options.Show == null && shown++ < 10)
                {
                    var retained = result.RetainedPath == null ? "" : $" · retained {result.RetainedPath}";
                    writer.Line($"{result.AssetId} · {result.Status} · current {result.CurrentPath} · destination {result.Destination}{retained} · {PhotoReport.Size(result.Bytes)} {result.Error}");
                }
            }

            if (resolved != null)
            {
                Emit(resolved, "recovery");
            }

            foreach (var other in plan.Other)
            {
                Emit(other);
            }

            var stopped = false;
            if (availableBytes == null)
            {
                error.WriteLine("Available space unknown. Verify capacity before relocation.");
            }
            else if (requiredBytes > availableBytes)
            {
                error.WriteLine("Insufficient repository space. Free space and preview again.");
                stopped = true;
            }

            if (journal == null || stopped)
            {
                foreach (var move in plan.Moves)
                {
                    token.ThrowIfCancellationRequested();
                    Emit(move.Preview());
                }
            }
            else
            {
                token.ThrowIfCancellationRequested();
                if (state?.Pending != null)
                {
                    recovering = true;
                    if (await state.ReconcileAsync(catalog, storage, token) != resolved)
                    {
                        throw new InvalidDataException("Placement changed during reconciliation. Preview again.");
                    }

                    if (resolved?.Status == "committed")
                    {
                        var pending = state.Pending;
                        await RetireAsync(new(pending.Original, pending.Destination, false), pending.Stage);
                    }

                    recovering = false;
                }

                journal.Begin(currentCount);
                var relocation = new PhotoRelocation(catalog, storage);
                foreach (var move in plan.Moves)
                {
                    token.ThrowIfCancellationRequested();
                    PhotoRelocationResult outcome;
                    var published = false;
                    try
                    {
                        outcome = await relocation.ApplyAsync(move, stage =>
                        {
                            if (stage == RelocationStage.Verified && move.Copy)
                            {
                                published = true;
                                copiedBytes += move.Original.FileSize;
                            }

                            journal.Save(move, stage);
                        }, token);
                        await RetireAsync(move, RelocationStage.Confirmed);
                        outcome = outcome with { RetainedPath = null };
                        journal.Advance();
                        relocated++;
                    }
                    catch (Exception exception) when (!token.IsCancellationRequested &&
                        exception is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or OperationCanceledException)
                    {
                        stopped = true;
                        Emit(move.Preview() with
                        {
                            Status = "unconfirmed",
                            Error = exception.Message,
                            Copied = published,
                            Bytes = published ? move.Original.FileSize : 0
                        });
                        error.WriteLine($"Stopped at {move.Original.AssetId}. {exception.Message} Keep both paths and run inspect-recovery --online.");
                        foreach (var unstarted in plan.Moves.Skip(relocated + 1))
                        {
                            Emit(unstarted.Preview() with { Status = "notStarted" });
                        }

                        break;
                    }

                    Emit(outcome);
                    if (relocated % 100 == 0)
                    {
                        error.WriteLine($"Relocation · {relocated} of {currentCount} confirmed.");
                    }
                }

                if (!stopped)
                {
                    journal.Finish();
                }
            }

            token.ThrowIfCancellationRequested();
            var remaining = currentCount - relocated;
            var exitCode = stopped || excluded > 0 ? 1 : 0;
            if (excluded > 0)
            {
                error.WriteLine($"Excluded {excluded} asset(s) during preflight. Review the report and correct the affected originals or ownership.");
            }

            if (writer.Text)
            {
                if (shown > 10)
                {
                    writer.Line("Showing the first ten moves. Use --show all for details.");
                }

                writer.Line($"Relocated {relocated} · verified new bytes {copiedBytes} · remaining {remaining} · excluded {excluded}");
                writer.Line($"Previous originals removed {removed} · empty folders {foldersRemoved} · empty years {yearsRemoved} · cleanup warnings {cleanupWarnings}");
                writer.Line(stopped ? "Stopped. Inspect recovery and review the current placement before retrying." :
                    journal == null ? "Preview only. Review before repeating with --apply." :
                    "Relocation pass closed. Verify with check-photos.");
            }
            else
            {
                writer.Record("summary", new
                {
                    options.Apply,
                    selection,
                    startingCount,
                    lastConfirmed = previous?.Confirmed ?? 0,
                    lastPassCount = previous?.PassCount ?? 0,
                    currentCount,
                    requiredBytes,
                    availableBytes,
                    relocated,
                    copiedBytes,
                    removed,
                    foldersRemoved,
                    yearsRemoved,
                    cleanupWarnings,
                    remaining,
                    excluded,
                    completed = !stopped,
                    exitCode
                });
            }

            writer.Publish();
            return exitCode;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            error.WriteLine($"Relocation cancelled after {relocated} confirmations. Inspect recovery and preview the original filters again.");
            return (int) PhotoExit.Cancelled;
        }
        catch (Exception exception) when (recovering && exception is ArgumentException or InvalidDataException)
        {
            error.WriteLine($"Blocked. {exception.Message} Preserve state and use inspect-recovery.");
            return (int) PhotoExit.RecoveryRequired;
        }
        catch (ArgumentException exception)
        {
            error.WriteLine(exception.Message);
            return (int) PhotoExit.Usage;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error.WriteLine($"Relocation or report stopped after {relocated} confirmations. {exception.Message} Inspect recovery before retrying.");
            return (int) PhotoExit.Failure;
        }
        finally
        {
            System.Console.CancelKeyPress -= Cancel;
        }
    }
}
