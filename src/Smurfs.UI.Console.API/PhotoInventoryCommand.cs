using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;

namespace Smurfs.UI.Console.API;

internal static class PhotoInventoryCommand
{
    internal static int Run(string source, TextWriter output, TextWriter error)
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
            var summary = inventory.Run(source,
                entry => output.WriteLine(JsonSerializer.Serialize(entry, JsonSerializerOptions.Web)),
                (path, message) => error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}"));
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
