using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Follows the WebClient detail, original and provenance routes for two occurrences of one managed image.
    /// </summary>
    [Fact]
    public async Task InspectsManagedPhotoDetails()
    {
        var first = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid()));
        var otherCollection = Guid.NewGuid();
        var second = await _client.RegisterPhotoAsync(new RegisterPhoto.Command
        {
            OperationId = Guid.NewGuid(),
            SourceId = otherCollection,
            OriginalRelativePath = "Inbox/Renamed.jpg",
            FilePath = "Originals/1973/Scan.jpg",
            FileHash = new string('b', 64),
            FileType = "JPEG",
            FileSize = 123,
            ExtractedMetadata = "{\"captureYear\":1973}"
        });
        Assert.Equal(first.PhotoId, second.PhotoId);
        Assert.Equal(first.PhotoAssetId, second.PhotoAssetId);
        var assetUrl = $"api/photoassets/{first.PhotoAssetId}";
        foreach (var route in new[] { assetUrl, assetUrl + "/sources" })
        {
            using var denied = await _http.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        var photo = await _http.GetFromJsonAsync<PhotoDto>($"api/photos/{first.PhotoId}");
        Assert.Equal(first.PhotoAssetId, photo!.PhotoAssetId);
        var original = await _http.GetFromJsonAsync<PhotoAssetDto>($"api/photoassets/{photo.PhotoAssetId}");
        Assert.Equal(first.PhotoAssetId, original!.Id);
        Assert.Equal("Originals/1973/Scan.jpg", original.RelativePath);
        Assert.Equal(original.RelativePath, photo.ManagedRelativePath);
        Assert.Equal(new string('b', 64), original.FileHash);
        Assert.Equal(123, original.FileSize);
        Assert.Equal("JPEG", original.FileType);
        var occurrences = await _http.GetFromJsonAsync<PhotoImportSourceDto[]>(assetUrl + "/sources");
        Assert.Equal(2, occurrences!.Length);
        Assert.All(occurrences, source =>
        {
            Assert.Equal(original.Id, source.PhotoAssetId);
            Assert.NotEqual(default, source.ImportedAt);
        });
        Assert.Contains(occurrences, source => source.SourceId == _sourceId &&
            source.OriginalRelativePath == "Album/Scan.jpg" && source.ExtractedMetadata == "camera evidence");
        Assert.Contains(occurrences, source => source.SourceId == otherCollection &&
            source.OriginalFileName == "Renamed.jpg" && source.OriginalRelativePath == "Inbox/Renamed.jpg" &&
            source.ExtractedMetadata == "{\"captureYear\":1973}");
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        Assert.Equal(1, await db.PhotoVersions.CountAsync(v => v.PhotoId == first.PhotoId));
        Assert.Equal(2, await db.PhotoImportSources.CountAsync(s => s.PhotoAssetId == original.Id));
    }

    /// <summary>
    /// Keeps a legacy path-only registration independent even when its recorded path matches a managed original.
    /// </summary>
    [Fact]
    public async Task InspectsLegacyPhotoWithoutAsset()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var created = await _http.PostAsJsonAsync("api/photos", new { filePath = _asset.RelativePath, title = "Legacy" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var photo = await _http.GetFromJsonAsync<PhotoDto>(created.Headers.Location!);
        Assert.Equal("Legacy", photo!.Title);
        Assert.Equal(_asset.RelativePath, photo.FilePath);
        Assert.Null(photo.PhotoAssetId);
        Assert.Null(photo.ManagedRelativePath);
    }
}
