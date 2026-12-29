using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Smurfs.API;
using Smurfs.API.Services;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.Persistence.API;
using Smurfs.Persistence.EFCore.Identity;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Runs the authenticated client against the API pipeline with isolated, migrated SQLite storage.
/// </summary>
public sealed partial class PhotoAssetApiTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });

    private readonly PhotoAsset _asset = new()
    {
        CreatedAt = DateTimeOffset.UtcNow,
        RelativePath = "Originals/1973/Family #1.jpg",
        FileHash = new string('a', 64),
        FileType = "JPEG",
        FileSize = 5000000000L,
        Width = 800,
        CameraModel = "Example"
    };

    private readonly PhotoRepositoryIdentity _repository = new(Guid.NewGuid(), null, DateTimeOffset.UtcNow);

    private const string Marker = ".smurfs-repository.json";

    private void MarkRepository(string root) =>
        File.WriteAllText(Path.Combine(root, Marker), System.Text.Json.JsonSerializer.Serialize(new
        {
            formatVersion = 1,
            repositoryId = _repository.Id,
            createdAt = _repository.CreatedAt
        }));

    private readonly Guid _sourceId = Guid.NewGuid();

    private IHost _host = null!;

    private SmurfsApiClient _client = null!;

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _host = new HostBuilder().ConfigureWebHostDefaults(web => web
            .UseUrls("http://127.0.0.1:0")
            .UseEnvironment(Environments.Development)
            .ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["ConnectionStrings:Sqlite"] = _connection.ConnectionString,
                ["TokenKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64))
            }))
            .UseStartup<Startup>()).Build();
        await _host.StartAsync();
        var addresses = _host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
        _http.BaseAddress = new Uri(Assert.Single(addresses.Addresses));
        _client = new SmurfsApiClient(_http);
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        await context.Database.MigrateAsync();
        context.Add(_repository);
        _http.DefaultRequestHeaders.Add(PhotoPairing.Header, _repository.Id.ToString("D"));
        context.PhotoImportSources.Add(new PhotoImportSource(_asset)
        {
            SourceId = _sourceId,
            OriginalFileName = "Family.jpg",
            OriginalRelativePath = "Album/Family.jpg",
            ImportedAt = DateTimeOffset.UtcNow,
            ExtractedMetadata = "{\"year\":1973}"
        });
        await context.SaveChangesAsync();
        var tokens = scope.ServiceProvider.GetRequiredService<TokenService>();
        _client.UseAccessToken(tokens.CreateToken(new AppUser { UserName = "test", Email = "test@example.invalid" }));
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _host.StopAsync();
        _host.Dispose();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// Checks the committed receipt, lost-response recovery, identical replay and conflicting input.
    /// </summary>
    [Fact]
    public async Task ResolvesUncertainRegistration()
    {
        var command = Registration(Guid.NewGuid());
        Assert.Null(await _client.FindPhotoRegistrationAsync(command.OperationId));
        using var anonymous = await _http.PostAsJsonAsync("api/photoregistrations", command);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var denied = await _http.GetAsync($"api/photoregistrations/{command.OperationId}");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using (var first = await _http.PostAsJsonAsync("api/photoregistrations", command))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.EndsWith(command.OperationId.ToString(), first.Headers.Location?.ToString());
        }

        // Discard the first response body and recover with a separate request.
        var result = await _client.FindPhotoRegistrationAsync(command.OperationId);
        Assert.NotNull(result);
        Assert.Equal(result, await _client.RegisterPhotoAsync(command));
        using var replay = await _http.PostAsJsonAsync("api/photoregistrations", command);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var conflict = await Assert.ThrowsAsync<ApiException>(() =>
            _client.RegisterPhotoAsync(Registration(command.OperationId, title: "Changed")));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(result, await _client.FindPhotoRegistrationAsync(command.OperationId));
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        var version = await context.PhotoVersions.SingleAsync();
        Assert.Equal(result.PhotoId, version.PhotoId);
        Assert.Equal(result.PhotoAssetId, version.PhotoAssetId);
        Assert.Equal(command.Title, version.Title);
        Assert.Equal(command.FilePath, version.FilePath);
        var source = Assert.Single(await _client.GetPhotoImportSourcesAsync(result.PhotoAssetId));
        Assert.Equal(result.PhotoImportSourceId, source.Id);
        Assert.Equal("Scan.jpg", source.OriginalFileName);
        Assert.Equal(command.ExtractedMetadata, source.ExtractedMetadata);
        Assert.Single(await context.Set<PhotoRegistrationReceipt>().ToListAsync());
    }

    /// <summary>
    /// Reuses originals and occurrences while refusing occupied paths, invalid input and deleted registrations.
    /// </summary>
    [Fact]
    public async Task RegistersAdditionalSourcesWithoutDuplicatingPhotos()
    {
        var first = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid()));
        var again = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), original: @"Album\Scan.jpg"));
        Assert.Equal(first.PhotoImportSourceId, again.PhotoImportSourceId);
        var other = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), original: "Other/Scan.jpg"));
        Assert.Equal(first.PhotoId, other.PhotoId);
        Assert.Equal(first.PhotoAssetId, other.PhotoAssetId);
        Assert.NotEqual(first.PhotoImportSourceId, other.PhotoImportSourceId);
        Assert.Equal(2, (await _client.GetPhotoImportSourcesAsync(first.PhotoAssetId)).Count);
        foreach (var command in new[]
        {
            Registration(Guid.NewGuid(), path: _asset.RelativePath, hash: 'c'),
            Registration(Guid.NewGuid(), path: "other.jpg"),
            Registration(Guid.NewGuid(), hash: 'a', path: _asset.RelativePath, size: _asset.FileSize),
            Registration(Guid.NewGuid(), size: 12)
        })
        {
            var conflict = await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(command));
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Null(await _client.FindPhotoRegistrationAsync(command.OperationId));
        }

        foreach (var invalid in new[]
        {
            Registration(Guid.Empty),
            Registration(Guid.NewGuid(), path: "Originals/1973/COM1/file.jpg", hash: 'e'),
            Registration(Guid.NewGuid(), path: "Originals/1973/one/two/file.jpg", hash: 'e'),
            Registration(Guid.NewGuid(), original: "../Scan.jpg"),
            Registration(Guid.NewGuid(), path: @"C:\root\Scan.jpg"),
            Registration(Guid.NewGuid(), hash: 'z'),
            Registration(Guid.NewGuid(), size: -1)
        })
        {
            var error = await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(invalid));
            Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        }

        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var deleted = await _http.DeleteAsync($"api/photos/{first.PhotoId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var blocked = await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(Registration(Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(first, await _client.RegisterPhotoAsync(Registration(first.OperationId)));
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        Assert.Single(await context.PhotoVersions.ToListAsync());
        Assert.NotNull((await context.Photos.SingleAsync()).DeletedAt);
        Assert.Equal(3, await context.Set<PhotoRegistrationReceipt>().CountAsync());
    }

    /// <summary>
    /// Forces the last insert to fail and checks that every earlier write is rolled back.
    /// </summary>
    [Fact]
    public async Task RollsBackFailedRegistration()
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER reject_receipt BEFORE INSERT ON PhotoRegistrationReceipts BEGIN SELECT RAISE(ABORT, 'fail'); END;");
        var command = Registration(Guid.NewGuid());
        var failure = await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(command));
        Assert.Equal(HttpStatusCode.InternalServerError, failure.StatusCode);
        Assert.Null(await _client.FindPhotoRegistrationAsync(command.OperationId));
        Assert.False(await context.PhotoVersions.AnyAsync());
        Assert.False(await context.Photos.AnyAsync());
        Assert.Single(await context.PhotoAssets.ToListAsync());
        Assert.Single(await context.PhotoImportSources.ToListAsync());
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_receipt;");
        var result = await _client.RegisterPhotoAsync(command);
        Assert.Equal(result, await _client.FindPhotoRegistrationAsync(command.OperationId));
        var clear = new ClearEncyclopedia.Handler(scope.ServiceProvider.GetRequiredService<Smurfs.Persistence.IUnitOfWorkFactory>());
        await clear.Handle(new(DataScope.Photos), CancellationToken.None);
        _http.DefaultRequestHeaders.Remove(PhotoPairing.Header);
        Assert.Null(await _client.FindPhotoRegistrationAsync(command.OperationId));
        Assert.False(await context.PhotoAssets.AnyAsync());
    }

    /// <summary>
    /// Exercises overlapping HTTP submissions using separate authenticated clients.
    /// </summary>
    [Fact]
    public async Task ConcurrentRetriesReturnOneRegistration()
    {
        var second = new SmurfsApiClient(_http);
        second.UseAccessToken(_client.GetAccessToken());
        var command = Registration(Guid.NewGuid());
        var results = await Task.WhenAll(_client.RegisterPhotoAsync(command), second.RegisterPhotoAsync(command));
        Assert.Equal(results[0], results[1]);
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        Assert.Single(await context.Set<PhotoRegistrationReceipt>().ToListAsync());
        Assert.Single(await context.PhotoVersions.ToListAsync());
    }

    /// <summary>
    /// Checks all six operations, including client batching and the distinct path comparison rules.
    /// </summary>
    [Fact]
    public async Task ReadsManagedOriginalsAndProvenance()
    {
        var specification = await _http.GetStringAsync("swagger/v1/swagger.json");
        Assert.Contains("/api/PhotoAssets/by-hashes", specification, StringComparison.OrdinalIgnoreCase);
        var asset = await _client.FindPhotoAssetAsync(_asset.Id);
        Assert.NotNull(asset);
        Assert.Equal(_asset.RelativePath, asset.RelativePath);
        Assert.Equal(_asset.FileSize, asset.FileSize);
        Assert.Equal(_asset.CameraModel, asset.CameraModel);
        Assert.Equal(_asset.FileHash, asset.FileHash);
        Assert.Equal(asset, await _client.FindPhotoAssetByHashAsync(_asset.FileHash.ToUpperInvariant()));
        Assert.Equal(asset, await _client.FindPhotoAssetByPathAsync(@"originals\1973\FAMILY #1.jpg"));
        var hashes = Enumerable.Range(0, 500).Select(i => i.ToString("x64")).Append(_asset.FileHash).Append(_asset.FileHash.ToUpperInvariant());
        var matches = await _client.FindPhotoAssetsByHashesAsync(hashes);
        Assert.Single(matches);
        Assert.Equal(asset, matches[_asset.FileHash.ToUpperInvariant()]);
        var source = Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id));
        Assert.Equal(_sourceId, source.SourceId);
        Assert.Equal(_asset.Id, source.PhotoAssetId);
        Assert.Equal("{\"year\":1973}", source.ExtractedMetadata);
        Assert.True(await _client.PhotoImportSourceExistsAsync(_sourceId, @"Album\Family.jpg", _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(_sourceId, "album/Family.jpg", _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(Guid.NewGuid(), source.OriginalRelativePath, _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(_sourceId, source.OriginalRelativePath, Guid.NewGuid()));
        Assert.Null(await _client.FindPhotoAssetAsync(Guid.NewGuid()));
        Assert.Null(await _client.FindPhotoAssetByHashAsync(new string('f', 64)));
        Assert.Null(await _client.FindPhotoAssetByPathAsync("unused.jpg"));
        Assert.Empty(await _client.GetPhotoImportSourcesAsync(Guid.NewGuid()));
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        Assert.Single(await context.PhotoAssets.ToListAsync());
        Assert.Single(await context.PhotoImportSources.ToListAsync());
        Assert.Empty(await context.Photos.ToListAsync());
    }

    /// <summary>
    /// Ensures anonymous calls are challenged before validation and rejected tokens are discarded.
    /// </summary>
    [Fact]
    public async Task RequiresAuthentication()
    {
        foreach (var route in new[] { $"{_asset.Id}", $"{_asset.Id}/sources", "by-hash", "by-hashes", "by-path", "sources/exists" })
        {
            using var response = route.StartsWith(_asset.Id.ToString(), StringComparison.Ordinal)
                ? await _http.GetAsync($"api/photoassets/{route}")
                : await _http.PostAsJsonAsync($"api/photoassets/{route}", new { });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        _client.UseAccessToken("invalid");
        var error = await Assert.ThrowsAsync<ApiException>(() => _client.FindPhotoAssetAsync(_asset.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Throws<InvalidOperationException>(() => _client.GetAccessToken());
    }

    /// <summary>
    /// Distinguishes malformed requests from legitimate misses.
    /// </summary>
    [Fact]
    public async Task RejectsInvalidLookups()
    {
        foreach (var lookup in new Func<Task>[]
        {
            () => _client.FindPhotoAssetAsync(Guid.Empty),
            () => _client.FindPhotoAssetByHashAsync("short"),
            () => _client.FindPhotoAssetsByHashesAsync([_asset.FileHash, new string('z', 64)]),
            () => _client.FindPhotoAssetByPathAsync("../outside"),
            () => _client.PhotoImportSourceExistsAsync(_sourceId, @"C:\local.jpg", _asset.Id)
        })
        {
            var error = await Assert.ThrowsAsync<ApiException>(lookup);
            Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        }

        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var response = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = Enumerable.Repeat(_asset.FileHash, 501) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var malformed = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = new string?[] { null } });
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        using var valid = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = new[] { _asset.FileHash, _asset.FileHash.ToUpperInvariant(), new string('b', 64) } });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(valid.Headers.CacheControl?.NoStore);
        Assert.Single((await valid.Content.ReadFromJsonAsync<PhotoAssetDto[]>())!);
    }

    private RegisterPhoto.Command Registration(Guid operationId, string original = "Album/Scan.jpg",
        string path = "Originals/1973/Scan.jpg", char hash = 'b', long size = 123, string title = "Scan") =>
        new()
        {
            OperationId = operationId,
            SourceId = _sourceId,
            OriginalRelativePath = original,
            ExtractedMetadata = "camera evidence",
            FilePath = path,
            FileHash = new string(hash, 64),
            FileSize = size,
            FileType = "JPEG",
            Title = title
        };
}
