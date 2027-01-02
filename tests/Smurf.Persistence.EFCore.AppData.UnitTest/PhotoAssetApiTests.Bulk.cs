using System.Net;
using System.Net.Http.Json;
using Smurfs.Application.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Verifies stale approval, replay, atomic rejection and archive lookup over HTTP.
    /// </summary>
    [Fact]
    public async Task BulkApprovals()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        var selection = new Dictionary<Guid, Guid>();
        foreach (var path in new[] { "one.jpg", "two.jpg" })
        {
            var response = await _http.PostAsJsonAsync("api/photos", new { filePath = path });
            response.EnsureSuccessStatusCode();
            var row = (await response.Content.ReadFromJsonAsync<UpdatePhoto.CreatedPhotoVersion>())!;
            selection.Add(row.Id, (await _http.GetFromJsonAsync<PhotoDto>("api/photos/" + row.Id))!.ArchiveId);
        }

        var batch = new PhotoBatch(Guid.NewGuid(), selection, [new("description", "append", "Album")]);
        var preview = await _http.PostAsJsonAsync("api/photos/bulk/preview", batch);
        preview.EnsureSuccessStatusCode();
        var review = (await preview.Content.ReadFromJsonAsync<PhotoBatchResult>())!;
        Assert.Equal(2, review.Rows!.Length);
        var approved = batch with { Preview = review.Preview, Confirm = true };
        const string url = "api/photos/bulk/apply";
        Assert.Equal(HttpStatusCode.Conflict, (await _http.PostAsJsonAsync(url, batch)).StatusCode);
        var saved = await _http.PostAsJsonAsync(url, approved);
        saved.EnsureSuccessStatusCode();
        var ids = (await saved.Content.ReadFromJsonAsync<PhotoBatchResult>())!.Archives;
        Assert.Equal(2, ids!.Length);
        Assert.Equal(ids, (await (await _http.PostAsJsonAsync(url, approved)).Content.ReadFromJsonAsync<PhotoBatchResult>())!.Archives);
        Assert.Equal(ids, (await _http.GetFromJsonAsync<PhotoBatchResult>("api/photos/bulk/" + batch.OperationId))!.Archives);
        Assert.Equal(HttpStatusCode.Conflict, (await _http.PostAsJsonAsync(url, approved with { OperationId = Guid.NewGuid() })).StatusCode);
    }
}
