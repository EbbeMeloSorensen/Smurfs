using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;

namespace Smurfs.UI.Console.API;

internal static class PhotoInventoryCommand
{
    internal static int Run(string source, TextWriter output, TextWriter error) =>
        RunAsync(source, null, null, output, error).GetAwaiter().GetResult();

    internal static Task<int> RunRepositoryAsync(string source, Guid? sourceId, IPhotoInventoryCatalog catalog,
        TextWriter output, TextWriter error) => RunAsync(source, sourceId, catalog, output, error);

    private static async Task<int> RunAsync(string source, Guid? sourceId, IPhotoInventoryCatalog? catalog,
        TextWriter output, TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            error.WriteLine("Specify a directory with --source.");
            return 2;
        }

        try
        {
            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(), new PhotoMetadataReader(),
                new Sha256PhotoChecksumCalculator());
            void Emit(InventoryEntry entry) => output.WriteLine(JsonSerializer.Serialize(entry, JsonSerializerOptions.Web));
            void Report(string path, string message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}");

            var summary = catalog == null
                ? inventory.Run(source, Emit, Report)
                : await new RepositoryInventory(inventory, catalog).RunAsync(source, sourceId, Emit, Report);
            output.WriteLine(JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));
            return summary.Failures == 0 ? 0 : 1;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
    }
}
