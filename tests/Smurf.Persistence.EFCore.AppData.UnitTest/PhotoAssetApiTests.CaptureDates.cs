using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smurfs.Application.Encyclopedia;
using CalendarRow = Smurfs.Application.Encyclopedia.EncyclopediaExport.CaptureDateRow;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Verifies inclusive overlap and containment before paging, including unknown dates and local time.
    /// </summary>
    [Fact]
    public async Task CaptureDateSearchFiltersBeforePaging()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        async Task Add(string name, CalendarRow? captureDate = null, DateTime? dateTaken = null)
        {
            using var response = await _http.PostAsJsonAsync("api/photos", new
            {
                filePath = $"search/{name}.jpg",
                captureDate,
                dateTaken,
                utcOffset = dateTaken == null ? null : "-03:00:00"
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        await Add("a");
        await Add("b", new("Year", null, null, 1965));
        await Add("c", new("Range", null, new(1965, 1, 1)));
        await Add("d", new("Month", new(1965, 7, 1), new(1965, 7, 31)));
        await Add("e", dateTaken: new DateTime(1965, 12, 31, 23, 59, 0));
        await Add("f", new("Year", new(1966, 1, 1), new(1966, 12, 31)));

        async Task<string> Names(string query)
        {
            var rows = await _http.GetFromJsonAsync<PhotoDto[]>("api/photos?filePath=search&" + query);
            return string.Concat(rows!.Select(row => Path.GetFileNameWithoutExtension(row.FilePath)));
        }

        const string period = "captureFrom=1965-01-01&captureTo=1965-12-31";
        Assert.Equal("bcde", await Names(period));
        Assert.Equal("de", await Names(period + "&captureMatch=definite"));
        Assert.Equal("e", await Names(period + "&captureMatch=definite&pageSize=1&pageNumber=2"));
        Assert.Equal("a", await Names("captureKind=unknown"));
        Assert.Equal("b", await Names("captureKind=approximate"));
        Assert.Equal("d", await Names(period + "&captureKind=month"));
        Assert.Equal("c", await Names("captureTo=1965-01-01&captureMatch=definite"));
        Assert.Equal("ef", await Names("captureFrom=1965-12-31&captureMatch=definite"));
        foreach (var invalid in new[] { "captureKind=bad", "captureMatch=bad", period + "&captureKind=unknown",
            "captureTo=1964-01-01&captureFrom=1965-01-01" })
        {
            using var response = await _http.GetAsync("api/photos?" + invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    /// <summary>
    /// Checks the capture interpretation on both sides of a correction using list and detail requests.
    /// </summary>
    [Fact]
    public async Task CaptureDateSnapshotsFollowKnowledgeTime()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        const string filePath = "family/album.jpg";
        var estimate = new CalendarRow("Year", new(1963, 1, 1), new(1967, 12, 31), 1965);
        using var created = await _http.PostAsJsonAsync("api/photos", new
        {
            filePath,
            captureDate = estimate,
            dateTakenEvidence = "Album"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var uri = created.Headers.Location!;
        var first = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(estimate, first.CaptureDate);
        Assert.Null(first.DateTaken);
        var versions = $"api/photos/{first.Id}/versions";
        var month = new CalendarRow("Month", new(1965, 7, 1), new(1965, 7, 31));
        var correction = new { filePath, expectedArchiveId = first.ArchiveId, captureDate = month };
        using var revised = await _http.PostAsJsonAsync(versions, correction);
        Assert.Equal(HttpStatusCode.Created, revised.StatusCode);
        using var stale = await _http.PostAsJsonAsync(versions, correction);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var second = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(month, second.CaptureDate);
        Assert.Equal("Album", second.DateTakenEvidence);
        using var unchanged = await _http.PostAsJsonAsync(versions,
            new { filePath, expectedArchiveId = second.ArchiveId, captureDate = month });
        Assert.Equal(HttpStatusCode.BadRequest, unchanged.StatusCode);
        using var evidence = await _http.PostAsJsonAsync(versions,
            new { filePath, expectedArchiveId = second.ArchiveId, dateTakenEvidence = "Diary" });
        Assert.Equal(HttpStatusCode.Created, evidence.StatusCode);
        var third = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal("Diary", third.DateTakenEvidence);
        Assert.Equal(month, third.CaptureDate);
        foreach (var expected in new[] { first, second, third })
        {
            var instant = Uri.EscapeDataString(expected.RecordedAt.ToOffset(TimeSpan.FromHours(2)).ToString("O"));
            var detail = await _http.GetFromJsonAsync<PhotoDto>($"api/photos/{first.Id}?knownAt={instant}");
            var list = await _http.GetFromJsonAsync<PhotoDto[]>($"api/photos?filePath=album&knownAt={instant}&pageSize=1");
            foreach (var actual in new[] { detail!, Assert.Single(list!) })
            {
                Assert.Equal(expected.ArchiveId, actual.ArchiveId);
                Assert.Equal(expected.CaptureDate, actual.CaptureDate);
                Assert.Equal(expected.DateTakenEvidence, actual.DateTakenEvidence);
                Assert.Null(actual.DateTaken);
            }
        }
    }

    /// <summary>
    /// Preserves omitted fields on old clients and permits explicit clearing and switches between date representations.
    /// </summary>
    [Fact]
    public async Task CaptureDateCorrectionsRespectOmissions()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        const string filePath = "scan.jpg";
        var range = new CalendarRow("Range", null, new(1972, 3, 14));
        using var created = await _http.PostAsJsonAsync("api/photos",
            new { filePath, captureDate = range, dateTakenEvidence = "Before the move" });
        var uri = created.Headers.Location!;
        var first = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        var versions = $"api/photos/{first.Id}/versions";
        using var legacy = await _http.PostAsJsonAsync(versions,
            new { filePath, expectedArchiveId = first.ArchiveId, title = "House", dateTaken = (string?) null });
        Assert.Equal(HttpStatusCode.Created, legacy.StatusCode);
        var retained = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(range, retained.CaptureDate);
        Assert.Equal(first.DateTakenEvidence, retained.DateTakenEvidence);
        using var cleared = await _http.PostAsJsonAsync(versions, new
        {
            filePath,
            expectedArchiveId = retained.ArchiveId,
            captureDate = (object?) null,
            dateTakenEvidence = (string?) null
        });
        Assert.Equal(HttpStatusCode.Created, cleared.StatusCode);
        var unknown = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Null(unknown.CaptureDate);
        Assert.Null(unknown.DateTakenEvidence);
        var day = new CalendarRow("Day", new(1965, 7, 14), new(1965, 7, 14));
        using var dated = await _http.PostAsJsonAsync(versions,
            new { filePath, expectedArchiveId = unknown.ArchiveId, captureDate = day });
        Assert.Equal(HttpStatusCode.Created, dated.StatusCode);
        var calendar = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Null(calendar.DateTaken);
        var stamp = new DateTime(1965, 7, 14);
        using var timestamp = await _http.PostAsJsonAsync(versions, new
        {
            filePath,
            expectedArchiveId = calendar.ArchiveId,
            captureDate = (object?) null,
            dateTaken = stamp,
            utcOffset = "02:00:00"
        });
        Assert.Equal(HttpStatusCode.Created, timestamp.StatusCode);
        var exact = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(stamp, exact.DateTaken);
        Assert.Null(exact.CaptureDate);
        Assert.Equal(TimeSpan.FromHours(2), exact.UtcOffset);
        using var revised = await _http.PostAsJsonAsync(versions,
            new { filePath, expectedArchiveId = exact.ArchiveId, captureDate = new { precision = "Year", nominalYear = 1965 } });
        Assert.Equal(HttpStatusCode.Created, revised.StatusCode);
        var circa = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(new CalendarRow("Year", null, null, 1965), circa.CaptureDate);
        Assert.Null(circa.DateTaken);
        Assert.Null(circa.UtcOffset);
    }

    /// <summary>
    /// Includes dating information in the retry identity and keeps later source evidence independent of accepted dates.
    /// </summary>
    [Fact]
    public async Task CaptureDateRegistrationProtectsRetries()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        var operation = Guid.NewGuid();
        var command = Registration(operation);
        var payload = JsonSerializer.SerializeToNode(command, JsonSerializerOptions.Web)!;
        Assert.False(payload.AsObject().ContainsKey("captureDate"));
        Assert.False(payload.AsObject().ContainsKey("dateTakenEvidence"));
        var row = new CalendarRow("Year", new(1973, 1, 1), new(1973, 12, 31));
        payload["captureDate"] = JsonSerializer.SerializeToNode(row, JsonSerializerOptions.Web);
        payload["dateTakenEvidence"] = "Caption";
        const string route = "api/photoregistrations";
        using var first = await _http.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var replay = await _http.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var result = (await _client.FindPhotoRegistrationAsync(operation))!;
        var uri = $"api/photos/{result.PhotoId}";
        var photo = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(row, photo.CaptureDate);
        Assert.Equal("Caption", photo.DateTakenEvidence);
        payload["dateTakenEvidence"] = "Different";
        using var conflict = await _http.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        payload["dateTakenEvidence"] = "Caption";
        payload["captureDate"] = new JsonObject { ["precision"] = "Year", ["nominalYear"] = 1974 };
        using var changed = await _http.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        payload["operationId"] = Guid.NewGuid();
        payload["originalRelativePath"] = "album/other.jpg";
        using var second = await _http.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(photo.ArchiveId, (await _http.GetFromJsonAsync<PhotoDto>(uri))!.ArchiveId);
        using var corrected = await _http.PostAsJsonAsync(uri + "/versions", new
        {
            photo.FilePath,
            expectedArchiveId = photo.ArchiveId,
            captureDate = new { precision = "Year", nominalYear = 1974 },
            dateTakenEvidence = "Diary"
        });
        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
        var current = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        Assert.Equal(result.PhotoAssetId, current.PhotoAssetId);
        Assert.Equal(photo.ManagedRelativePath, current.ManagedRelativePath);
        Assert.Equal(1974, current.CaptureDate!.NominalYear);
        var sources = await _client.GetPhotoImportSourcesAsync(result.PhotoAssetId);
        Assert.Equal(2, sources.Count);
        Assert.All(sources, source => Assert.Equal("camera evidence", source.ExtractedMetadata));
    }

    /// <summary>
    /// Rejects inconsistent bounds and mixed timestamps before creating registrations or superseding history.
    /// </summary>
    [Fact]
    public async Task CaptureDateValidationIsAtomic()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var created = await _http.PostAsJsonAsync("api/photos", new { filePath = "valid.jpg" });
        var uri = created.Headers.Location!;
        var photo = (await _http.GetFromJsonAsync<PhotoDto>(uri))!;
        var command = Registration(Guid.NewGuid());
        var payload = JsonSerializer.SerializeToNode(command, JsonSerializerOptions.Web)!;
        foreach (var invalid in new[]
        {
            """{"precision":"Year","earliestDate":"1965-07-14","latestDate":"1965-12-31"}""",
            """{"precision":"Month","nominalYear":1972,"nominalMonth":13}""",
            """{"precision":"Day","earliestDate":"1965-02-29"}""",
            """{"precision":"Range","earliestDate":"1966-01-01","latestDate":"1965-12-31"}""",
            """{"precision":"Range"}""",
            """{"precision":"Year","nominalYear":1973,"unknown":true}""",
            """{"precision":"Century"}"""
        })
        {
            payload["captureDate"] = JsonNode.Parse(invalid);
            using var registration = await _http.PostAsJsonAsync("api/photoregistrations", payload);
            Assert.Equal(HttpStatusCode.BadRequest, registration.StatusCode);
            var body = new { filePath = "invalid.jpg", captureDate = JsonNode.Parse(invalid), expectedArchiveId = photo.ArchiveId };
            using var correction = await _http.PostAsJsonAsync(uri + "/versions", body);
            Assert.Equal(HttpStatusCode.BadRequest, correction.StatusCode);
            using var invalidCreate = await _http.PostAsJsonAsync("api/photos",
                new { body.filePath, body.captureDate });
            Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        }

        using var mixed = await _http.PostAsJsonAsync("api/photos", new
        {
            filePath = "invalid.jpg",
            dateTaken = "1973-01-01T00:00:00",
            captureDate = new { precision = "Year", nominalYear = 1973 }
        });
        Assert.Equal(HttpStatusCode.BadRequest, mixed.StatusCode);
        Assert.Null(await _client.FindPhotoRegistrationAsync(command.OperationId));
        Assert.Equal(photo.ArchiveId, (await _http.GetFromJsonAsync<PhotoDto>(uri))!.ArchiveId);
        Assert.Single((await _http.GetFromJsonAsync<PhotoDto[]>("api/photos"))!);
    }
}
