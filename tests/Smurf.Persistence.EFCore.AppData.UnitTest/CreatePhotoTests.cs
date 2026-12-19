using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies the photo creation contract and persistence on migrated SQLite.
/// </summary>
public sealed class CreatePhotoTests
{
    /// <summary>
    /// Rejects missing paths and fields controlled by the server.
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"filePath":"photo.jpg","recordedAt":"2020-01-01T00:00:00Z"}""")]
    [InlineData("""{"filePath":"photo.jpg","validFrom":"2020-01-01"}""")]
    public void RejectsInvalidBody(string body)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreatePhoto.Command>(body, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Checks validation, server timestamps and optional metadata on the first version.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatesPhotoAndInitialVersion(bool includeMetadata)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var handler = new CreatePhoto.Handler(new UnitOfWorkFactory(
            scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>()));
        var ct = CancellationToken.None;

        foreach (var command in new[]
        {
            new CreatePhoto.Command { FilePath = " " },
            new CreatePhoto.Command { FilePath = "photo.jpg", Latitude = -91 },
            new CreatePhoto.Command { FilePath = "photo.jpg", Longitude = 181 },
            new CreatePhoto.Command { FilePath = "photo.jpg", Orientation = 9 },
            new CreatePhoto.Command { FilePath = "photo.jpg", Width = 0 },
            new CreatePhoto.Command { FilePath = "photo.jpg", Height = -1 },
            new CreatePhoto.Command { FilePath = "photo.jpg", FileSize = -1 },
            new CreatePhoto.Command { FilePath = "photo.jpg", FileHash = "invalid" },
            new CreatePhoto.Command { FilePath = "photo.jpg", UtcOffset = TimeSpan.FromHours(15) },
            new CreatePhoto.Command { FilePath = "photo.jpg", DateTaken = DateTime.UtcNow }
        })
        {
            Assert.False((await handler.Handle(command, ct)).IsSuccess);
        }

        Assert.False(await context.Photos.AnyAsync(ct));
        Assert.False(await context.PhotoVersions.AnyAsync(ct));

        var json = includeMetadata ? """
            {
              "filePath": " photos/harbour.jpg ", "title": "Harbour", "description": "Winter",
              "category": "Travel", "source": "Archive", "photographer": "Ada", "copyright": "Ada 2024",
              "dateTaken": "2024-12-31T10:15:30", "utcOffset": "-03:30:00",
              "latitude": 55.67, "longitude": 12.56, "altitude": -1.5, "width": 4000, "height": 3000,
              "orientation": 6, "fileSize": 5000000000, "fileType": "JPEG", "cameraMake": "Example",
              "cameraModel": "X1", "fileHash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
            }
            """ : """{"filePath":"photos/harbour.jpg"}""";
        var request = JsonSerializer.Deserialize<CreatePhoto.Command>(json, JsonSerializerOptions.Web);
        Assert.NotNull(request);
        var result = await handler.Handle(request, ct);
        Assert.True(result.IsSuccess);
        var photo = await context.Photos.SingleAsync(ct);
        var version = await context.PhotoVersions.SingleAsync(ct);
        Assert.Equal(photo.Id, result.Value);
        Assert.Equal(photo.Id, version.PhotoId);
        Assert.Equal(photo.CreatedAt, version.RecordedAt);
        Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt);
        Assert.Equal("photos/harbour.jpg", version.FilePath);
        Assert.Equal(request.Title, version.Title);
        Assert.Equal(request.Description, version.Description);
        Assert.Equal(request.Category, version.Category);
        Assert.Equal(request.Source, version.Source);
        Assert.Equal(request.Photographer, version.Photographer);
        Assert.Equal(request.Copyright, version.Copyright);
        Assert.Equal(request.DateTaken, version.DateTaken);
        Assert.Equal(request.UtcOffset, version.UtcOffset);
        Assert.Equal(request.Latitude, version.Latitude);
        Assert.Equal(request.Longitude, version.Longitude);
        Assert.Equal(request.Altitude, version.Altitude);
        Assert.Equal(request.Width, version.Width);
        Assert.Equal(request.Height, version.Height);
        Assert.Equal(request.Orientation, version.Orientation);
        Assert.Equal(request.FileSize, version.FileSize);
        Assert.Equal(request.FileType, version.FileType);
        Assert.Equal(request.CameraMake, version.CameraMake);
        Assert.Equal(request.CameraModel, version.CameraModel);
        Assert.Equal(request.FileHash, version.FileHash);
    }
}
