using System.Text.Json;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal static class PhotoInventoryCommand
{
    internal static async Task<int> RelocateAsync(string root, Guid assetId, bool apply,
        IPhotoRelocationCatalog catalog, TextWriter output)
    {
        var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
        using var lease = apply ? storage.OpenRelocationLease() : null;
        var result = await new PhotoRelocation(catalog, storage).RunAsync(assetId, apply);
        output.WriteLine(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
        return 0;
    }

    internal static int Assess(string source, string root, IReadOnlyList<CleanupOriginal> manifest,
        TextWriter output, TextWriter error, PhotoSourceSelection selection)
    {
        var findings = LocalPhotoCleanup.Scan(source, root, manifest,
            (path, message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}"), selection);
        foreach (var finding in findings)
        {
            output.WriteLine(JsonSerializer.Serialize(finding, JsonSerializerOptions.Web));
        }

        var summary = PhotoCleanup.Summarize(findings);
        output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
        return summary.Failures == 0 ? 0 : 1;
    }

    internal static int Check(string root, IReadOnlyList<PhotoIntegrityAsset> manifest, TextWriter output, bool adopting = false)
    {
        var checksums = new Sha256PhotoChecksumCalculator();
        var check = new PhotoIntegrityCheck(RepositoryMarker.Originals(root, checksums, adopting), checksums);
        var summary = check.Run(manifest, finding => output.WriteLine(JsonSerializer.Serialize(finding, JsonSerializerOptions.Web)));
        output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
        return summary.Verified == summary.Registered && summary.Unregistered == 0 &&
            summary.Duplicates == 0 && summary.Failures == 0 ? 0 : 1;
    }

    internal static async Task<int> ImportAsync(string source, Guid sourceId, string root, Uri address, IPhotoImportCatalog catalog,
        TextWriter output, TextWriter error, PhotoSourceSelection selection, string? year = null, string? subfolder = null,
        string? evidence = null, string? collection = null)
    {
        var checksums = new Sha256PhotoChecksumCalculator();
        var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(selection), new PhotoMetadataReader(), checksums,
            new PhotoPlacementPolicy(year == null ? null : PhotoPlacementPolicy.ParseYear(year), subfolder, evidence));
        var storage = new LocalPhotoRepository(root, checksums);
        IPhotoImportJournal checkpoint;
        try
        {
            checkpoint = selection.OpenJournal(root, source, sourceId, address, year, subfolder, evidence, collection);
        }
        catch (InvalidDataException exception)
        {
            error.WriteLine(exception.Message);
            return (int) PhotoExit.RecoveryRequired;
        }

        using var journal = checkpoint;
        var import = new ManagedPhotoImport(inventory, storage, catalog, journal);
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        System.Console.CancelKeyPress += Cancel;
        try
        {
            var summary = await import.RunAsync(source, sourceId,
                entry => output.WriteLine(JsonSerializer.Serialize(entry, JsonSerializerOptions.Web)),
                (path, message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}"), cancellation.Token);
            output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
            return summary.RecoveryRequired ? (int) PhotoExit.RecoveryRequired : summary.Failures == 0 ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            error.WriteLine("Import cancelled. Use inspect-recovery and repeat the original selection, placement and evidence to resume.");
            return (int) PhotoExit.Cancelled;
        }
        finally
        {
            System.Console.CancelKeyPress -= Cancel;
        }
    }

    internal static int Copy(string source, string root, TextWriter output, TextWriter error)
    {
        var checksums = new Sha256PhotoChecksumCalculator();
        var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(new PhotoSourceSelection(recursive: true)),
            new PhotoMetadataReader(), checksums);
        var copy = new PhotoCopy(inventory, new LocalPhotoRepository(root, checksums));
        var summary = copy.Run(source,
            entry => output.WriteLine(JsonSerializer.Serialize(entry, JsonSerializerOptions.Web)),
            (path, message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}"));
        output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
        return summary.Failures == 0 ? 0 : 1;
    }

    internal static int Run(string source, TextWriter output, TextWriter error, string? root = null,
        PhotoSourceSelection? selection = null) =>
        PreviewAsync(Options(source, root, selection), null, output, error).GetAwaiter().GetResult();

    internal static Task<int> RunRepositoryAsync(string source, Guid? sourceId, IPhotoInventoryCatalog catalog,
        TextWriter output, TextWriter error, string? root = null, PhotoSourceSelection? selection = null)
    {
        var options = Options(source, root, selection);
        options.Repository = true;
        options.SourceId = sourceId;
        return PreviewAsync(options, catalog, output, error);
    }

    private static InventoryPhotos Options(string source, string? root, PhotoSourceSelection? selection) => new()
    {
        Source = source,
        RepositoryRoot = root,
        Directory = selection?.Directory,
        Recursive = selection?.Recursive ?? false,
        Format = "json"
    };

    internal static PhotoPlacementPolicy Policy(PhotoPlacementOptions options)
    {
        if (options is InventoryPhotos preview && (preview.Format is not ("text" or "csv" or "json") ||
            preview.Show is not (null or "all" or "conflicts" or "duplicates" or "errors")))
        {
            throw new ArgumentException("Use --format text, csv or json and --show all, conflicts, duplicates or errors.");
        }

        return new PhotoPlacementPolicy(options.Year == null ? null : PhotoPlacementPolicy.ParseYear(options.Year),
            options.Subfolder, options.DateEvidence);
    }

    internal static async Task<int> PreviewAsync(InventoryPhotos options, IPhotoInventoryCatalog? catalog,
        TextWriter output, TextWriter error, CancellationToken token = default)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        var scanned = 0L;
        System.Console.CancelKeyPress += Cancel;
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(options.Source);
            var policy = Policy(options);
            var checksums = new Sha256PhotoChecksumCalculator();
            var storage = options.RepositoryRoot == null ? null : new LocalPhotoRepository(options.RepositoryRoot, checksums);
            var scan = new FileSystemPhotoInventorySource(options.Selection);
            using var writer = new PhotoReport(options.Format, options.Output, output, InventoryReport.Columns,
                options.Source, options.RepositoryRoot);
            var report = new InventoryReport(options, writer, policy);
            var stop = cancellation.Token;
            void Progress(long count)
            {
                scanned = count;
                stop.ThrowIfCancellationRequested();
                if (count % 100 == 0)
                {
                    error.WriteLine($"Inventory - {count} files scanned.");
                }
            }

            void Compare(int done, int count)
            {
                if (count >= 100 && done % 100 == 0)
                {
                    error.WriteLine($"Inventory - {done} of {count} files compared.");
                }
            }

            var started = false;
            void Begin()
            {
                if (!started)
                {
                    report.Begin();
                    started = true;
                }
            }

            void Emit(InventoryEntry entry)
            {
                stop.ThrowIfCancellationRequested();
                Begin();
                report.File(entry);
            }

            void Problem(string path, string message)
            {
                error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}");
                report.Problem(path, message);
            }

            var inventory = new PhotoInventory(scan, new PhotoMetadataReader(), checksums, policy, Progress);
            stop.ThrowIfCancellationRequested();
            var summary = catalog == null && storage == null
                ? inventory.Run(options.Source, Emit, Problem)
                : await new RepositoryInventory(inventory, catalog, storage, Compare).RunAsync(options.Source, options.SourceId, Emit, Problem, stop);
            stop.ThrowIfCancellationRequested();
            var exit = summary.Failures == 0 ? (int) PhotoExit.Completed : (int) PhotoExit.Failure;
            Begin();
            report.Finish(summary, scan, exit);
            stop.ThrowIfCancellationRequested();
            writer.Publish();
            return exit;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            error.WriteLine($"Inventory cancelled after {scanned} files. No changes made. Restart the scan from the beginning.");
            return (int) PhotoExit.Cancelled;
        }
        catch (ArgumentException exception)
        {
            error.WriteLine(exception.Message);
            return (int) PhotoExit.Usage;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error.WriteLine($"Inventory stopped after {scanned} files. {exception.Message} Check the paths and restart the scan.");
            return (int) PhotoExit.Failure;
        }
        finally
        {
            System.Console.CancelKeyPress -= Cancel;
        }
    }
}
