using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal static partial class PhotoInventoryCommand
{
    internal static async Task<int> ImportAsync(string source, Guid sourceId, string root, Uri address, IPhotoImportCatalog catalog,
        TextWriter output, TextWriter error, ImportPhotos options, Func<string, long?>? capacity = null)
    {
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        long files = 0;
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        void Progress(long count)
        {
            files = count;
            token.ThrowIfCancellationRequested();
            if (count % 100 == 0)
            {
                error.WriteLine($"Import · {count} files scanned.");
            }
        }

        void Compare(int done, int total)
        {
            if (total >= 100 && done % 100 == 0)
            {
                error.WriteLine($"Import · {done} of {total} files compared.");
            }
        }

        System.Console.CancelKeyPress += Cancel;
        try
        {
            var policy = Policy(options);
            var selection = options.Selection;
            var scan = new FileSystemPhotoInventorySource(selection);
            var checksums = new Sha256PhotoChecksumCalculator();
            var inventory = new PhotoInventory(scan, new PhotoMetadataReader(), checksums, policy, Progress);
            var storage = new LocalPhotoRepository(root, checksums);
            using var writer = new PhotoReport(options.Format, options.Output, output, ImportReport.Columns, source, root);
            var report = new ImportReport(options, writer, error);
            using var journal = selection.OpenJournal(root, source, sourceId, address, options.Year, options.Subfolder,
                options.DateEvidence, options.CollectionName);
            report.Begin(source, sourceId, root);
            var import = new ManagedPhotoImport(inventory, storage, catalog, journal,
                bytes => report.Capacity(bytes, (capacity ?? AvailableBytes)(root)), Compare);
            var summary = await import.RunAsync(source, sourceId, report.File, report.Problem, token);
            var exit = summary.RecoveryRequired ? (int) PhotoExit.RecoveryRequired : summary.Failures == 0 ? 0 : 1;
            if (exit != 0)
            {
                error.WriteLine($"Import stopped after {summary.Registered} registrations. Keep all files and use inspect-recovery before retrying.");
            }
            else
            {
                token.ThrowIfCancellationRequested();
            }

            report.Finish(summary, source, sourceId, root, scan, files, journal.Pending != null, exit);
            return exit;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            error.WriteLine($"Import cancelled after scanning {files} files. Use inspect-recovery and repeat the original selection, placement and evidence to resume.");
            return (int) PhotoExit.Cancelled;
        }
        catch (InvalidDataException exception)
        {
            error.WriteLine($"{exception.Message} Use inspect-recovery before retrying.");
            return (int) PhotoExit.RecoveryRequired;
        }
        catch (ArgumentException exception)
        {
            error.WriteLine(exception.Message);
            return (int) PhotoExit.Usage;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error.WriteLine($"Import or report failed. {exception.Message} Keep completed work and use inspect-recovery before retrying.");
            return (int) PhotoExit.Failure;
        }
        finally
        {
            System.Console.CancelKeyPress -= Cancel;
        }
    }

    private static long? AvailableBytes(string root)
    {
        try
        {
            var volume = DriveInfo.GetDrives().Where(drive =>
                Path.GetFullPath(root).StartsWith(drive.Name, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                .MaxBy(drive => drive.Name.Length);
            return volume?.AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
