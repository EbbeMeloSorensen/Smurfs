using System.Text.Json;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;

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
        TextWriter output, TextWriter error, PhotoSourceSelection selection)
    {
        var checksums = new Sha256PhotoChecksumCalculator();
        var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(selection), new PhotoMetadataReader(), checksums);
        var storage = new LocalPhotoRepository(root, checksums);
        using var journal = selection.OpenJournal(root, source, sourceId, address);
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
            return summary.Failures == 0 ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            error.WriteLine("Import cancelled. Rerun with the same source, collection ID, repository, API, directory and recursion options to resume.");
            return 1;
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
        RunAsync(source, null, null, output, error, root, selection).GetAwaiter().GetResult();

    internal static Task<int> RunRepositoryAsync(string source, Guid? sourceId, IPhotoInventoryCatalog catalog,
        TextWriter output, TextWriter error, string? root = null,
        PhotoSourceSelection? selection = null) => RunAsync(source, sourceId, catalog, output, error, root, selection);

    private static async Task<int> RunAsync(string source, Guid? sourceId, IPhotoInventoryCatalog? catalog,
        TextWriter output, TextWriter error, string? root, PhotoSourceSelection? selection)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            error.WriteLine("Specify a directory with --source.");
            return 2;
        }

        try
        {
            var checksums = new Sha256PhotoChecksumCalculator();
            var storage = root == null ? null : new LocalPhotoRepository(root, checksums);
            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(selection), new PhotoMetadataReader(), checksums);
            void Emit(InventoryEntry entry) => output.WriteLine(JsonSerializer.Serialize(entry, JsonSerializerOptions.Web));
            void Report(string path, string message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}");

            var summary = catalog == null && storage == null
                ? inventory.Run(source, Emit, Report)
                : await new RepositoryInventory(inventory, catalog, storage).RunAsync(source, sourceId, Emit, Report);
            output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
            return summary.Failures == 0 ? 0 : 1;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
    }
}
