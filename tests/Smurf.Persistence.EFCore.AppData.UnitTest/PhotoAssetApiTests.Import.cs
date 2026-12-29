using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.API;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Authentication;
using Smurfs.UI.Console.API.Verbs;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Imports distinct occurrences once, honoring both API and local collisions, then refuses damaged originals.
    /// </summary>
    [Fact]
    public async Task ImportsVerifiedOriginals()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var folder = lab.CreateSubdirectory("Repository/Originals/2020");
            var blocker = Path.Combine(folder.FullName, $"Scan_{hash[..8]}.tif");
            File.WriteAllText(blocker, "keep");
            await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), path: "Originals/2020/Scan.tif", hash: 'c'));
            File.WriteAllBytes(Path.Combine(options.Source, "Second.tif"), bytes);
            File.WriteAllText(Path.Combine(options.Source, "notes.txt"), "sidecar");

            var first = await ImportAsync(options, _client);
            Assert.True(first.Exit == 0, first.Error);
            Assert.Contains("\"copied\":1", first.Output);
            Assert.Contains("\"registered\":2", first.Output);
            Assert.Contains("\"skipped\":1", first.Output);
            var target = Path.Combine(folder.FullName, $"Scan_{hash[..12]}.tif");
            Assert.Equal(bytes, File.ReadAllBytes(target));
            Assert.Equal("keep", File.ReadAllText(blocker));
            var asset = (await _client.FindPhotoAssetsByHashesAsync([hash]))[hash];
            Assert.Equal($"Originals/2020/Scan_{hash[..12]}.tif", asset.RelativePath);
            Assert.NotNull(asset.Width);
            var sources = await _client.GetPhotoImportSourcesAsync(asset.Id);
            Assert.Equal(2, sources.Count);
            Assert.All(sources, item => Assert.Equal(_sourceId, item.SourceId));

            var retry = await ImportAsync(options, _client);
            Assert.Equal(0, retry.Exit);
            Assert.Contains("\"alreadyRecorded\":2", retry.Output);
            Assert.Contains("\"copied\":0", retry.Output);
            File.WriteAllBytes(Path.Combine(options.Source, "Another.tif"), bytes);
            var additional = await ImportAsync(options, _client);
            Assert.Equal(0, additional.Exit);
            Assert.Contains("\"registered\":1", additional.Output);
            Assert.Contains("\"copied\":0", additional.Output);

            File.WriteAllBytes(Path.Combine(options.Source, "Last.tif"), bytes);
            bytes[0] ^= 1;
            File.WriteAllBytes(target, bytes);
            Assert.Equal(1, (await ImportAsync(options, _client)).Exit);
            Assert.Equal(bytes, File.ReadAllBytes(target));
            File.Delete(target);
            Assert.Equal(1, (await ImportAsync(options, _client)).Exit);
            Assert.False(File.Exists(target));
            Assert.Equal(3, (await _client.GetPhotoImportSourcesAsync(asset.Id)).Count);
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(2, await db.PhotoVersions.CountAsync());
            Assert.Equal(4, await db.Set<PhotoRegistrationReceipt>().CountAsync());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Drops a request before commit or its response after commit and checks receipt recovery and safe reruns.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecoversManagedImport(bool afterCommit)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var handler = new DropRegistration(afterCommit);
            using var http = new HttpClient(handler) { BaseAddress = _http.BaseAddress };
            var client = new SmurfsApiClient(http);
            var first = await ImportAsync(options, client);
            Assert.Equal(afterCommit ? 0 : 1, first.Exit);
            var operation = Assert.Single(handler.Operations);
            Assert.Contains(operation.ToString(), first.Output);
            Assert.Equal(afterCommit, await _client.FindPhotoRegistrationAsync(operation) != null);
            var target = Path.Combine(options.RepositoryRoot!, "Originals/2020/Scan.tif");
            Assert.Equal(File.ReadAllBytes(Path.Combine(options.Source, "Scan.tif")), File.ReadAllBytes(target));

            var retry = await ImportAsync(options, client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Contains("\"copied\":0", retry.Output);
            Assert.Equal(afterCommit ? 1 : 2, handler.Operations.Count);
            Assert.All(handler.Operations, id => Assert.Equal(operation, id));
            Assert.NotNull(await _client.FindPhotoRegistrationAsync(operation));
            Assert.Single(Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray());
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(1, await db.PhotoVersions.CountAsync());
            Assert.Equal(1, await db.Set<PhotoRegistrationReceipt>().CountAsync());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Launches the real command against the disposable API. Invalid credentials must prevent local writes.
    /// </summary>
    [Fact]
    public async Task ManagedImportCommandRequiresAuthentication()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var info = ImportProcess(lab, options);
            foreach (var valid in new[] { false, true })
            {
                info.Environment["SMURFS_API_TOKEN"] = valid ? _client.GetAccessToken() : "invalid";
                using var process = Process.Start(info)!;
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                Assert.True(process.ExitCode == (valid ? 0 : 1), await error);
                if (valid)
                {
                    Assert.Contains("\"registered\":1", await output);
                    Assert.Single(Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray());
                }
                else
                {
                    Assert.Equal(Path.Combine(options.RepositoryRoot!, Marker), Assert.Single(Directory.GetFileSystemEntries(options.RepositoryRoot!)));
                }
            }
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Changes the inbox after scanning and confirms the failed verification never reaches registration.
    /// </summary>
    [Fact]
    public async Task ManagedImportRejectsChangedSource()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            using var http = new HttpClient(new ChangeSource(Path.Combine(options.Source, "Scan.tif")))
            {
                BaseAddress = _http.BaseAddress
            };
            var result = await ImportAsync(options, new SmurfsApiClient(http));
            Assert.Equal(1, result.Exit);
            Assert.Contains("verification", result.Error);
            Assert.Empty(Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories)
                .Where(file => Path.GetFileName(file) is not (Marker or "batch.json")).ToArray());
            Assert.True(File.Exists(Path.Combine(options.RepositoryRoot!, ".smurfs", "batch.json")));
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Empty(await db.Set<PhotoRegistrationReceipt>().ToListAsync());
            Assert.Empty(await db.PhotoVersions.ToListAsync());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private sealed class ChangeSource(string file) : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/by-path", StringComparison.Ordinal))
            {
                var bytes = File.ReadAllBytes(file);
                bytes[0] ^= 1;
                File.WriteAllBytes(file, bytes);
            }

            return base.SendAsync(request, token);
        }
    }

    /// <summary>
    /// Runs the guide's three GIFs after a manual registration and offline copy, then repeats the import.
    /// </summary>
    [Fact]
    public async Task ManagedImportCompletesTutorial()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var inbox = lab.CreateSubdirectory("Inbox");
            var a = inbox.CreateSubdirectory("A");
            var b = inbox.CreateSubdirectory("B");
            var options = new ImportPhotos
            {
                Source = inbox.FullName,
                Recursive = true,
                RepositoryRoot = lab.CreateSubdirectory("Repository").FullName,
                SourceId = _sourceId
            };
            var bytes = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");
            File.WriteAllBytes(Path.Combine(a.FullName, "Photo.gif"), bytes);
            File.WriteAllBytes(Path.Combine(a.FullName, "Renamed.gif"), bytes);
            await _client.RegisterPhotoAsync(new RegisterPhoto.Command
            {
                OperationId = Guid.NewGuid(),
                SourceId = _sourceId,
                OriginalRelativePath = Path.Combine("A", "Photo.gif"),
                FilePath = "Originals/UnknownYear/Photo.gif",
                FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                FileSize = bytes.Length,
                FileType = "GIF",
                Title = "Tutorial original"
            });
            bytes[16] = 0;
            File.WriteAllBytes(Path.Combine(b.FullName, "Photo.gif"), bytes);
            Assert.Equal(0, PhotoInventoryCommand.Copy(options.Source, options.RepositoryRoot, TextWriter.Null, TextWriter.Null));
            MarkRepository(options.RepositoryRoot);
            var first = await ImportAsync(options, _client);
            Assert.True(first.Exit == 0, first.Error);
            Assert.Contains("\"copied\":0,\"registered\":2,\"alreadyRecorded\":1", first.Output);
            var retry = await ImportAsync(options, _client);
            Assert.Equal(0, retry.Exit);
            Assert.Contains("\"copied\":0,\"registered\":0,\"alreadyRecorded\":3", retry.Output);
            Assert.Equal(2, Directory.GetFiles(options.RepositoryRoot, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray().Length);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private ProcessStartInfo ImportProcess(DirectoryInfo lab, ImportPhotos options)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = lab.FullName,
            ArgumentList =
            {
                "exec", "--runtimeconfig", Path.ChangeExtension(typeof(PhotoAssetApiTests).Assembly.Location, ".runtimeconfig.json"),
                typeof(PhotoInventoryCommand).Assembly.Location, "import-photos", "--source", options.Source,
                "--repository-root", options.RepositoryRoot!, "--source-id", options.SourceId!.Value.ToString()
            }
        };
        info.Environment["Api__BaseUrl"] = _http.BaseAddress!.AbsoluteUri;
        return info;
    }

    private ImportPhotos CreateImport(DirectoryInfo lab)
    {
        var inbox = lab.CreateSubdirectory("Inbox");
        File.WriteAllBytes(Path.Combine(inbox.FullName, "Scan.tif"), Convert.FromBase64String(PhotoInventoryTests.CameraFixture));
        MarkRepository(lab.CreateSubdirectory("Repository").FullName);
        return new ImportPhotos
        {
            Source = inbox.FullName,
            SourceId = _sourceId,
            RepositoryRoot = lab.CreateSubdirectory("Repository").FullName
        };
    }

    private async Task<(int Exit, string Output, string Error)> ImportAsync(ImportPhotos options, SmurfsApiClient client)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var console = new ApiConsole(client, _http.BaseAddress!, new PlatformTokenStore(), TextReader.Null,
            output, error, () => throw new InvalidOperationException(), true, _client.GetAccessToken());
        var exit = await console.ImportAsync(options);
        return (exit, output.ToString(), error.ToString());
    }

    private sealed class DropRegistration(bool afterCommit, bool disconnect = false) : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        internal List<Guid> Operations { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (disconnect && Operations.Count > 0)
            {
                throw new HttpRequestException("Simulated outage during receipt lookup.");
            }

            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/photoregistrations")
            {
                var command = await request.Content!.ReadFromJsonAsync<RegisterPhoto.Command>(cancellationToken: token);
                Operations.Add(command!.OperationId);
                if (Operations.Count == 1)
                {
                    if (afterCommit)
                    {
                        using var response = await base.SendAsync(request, token);
                        response.EnsureSuccessStatusCode();
                    }

                    throw new HttpRequestException("Simulated connection loss.");
                }
            }

            return await base.SendAsync(request, token);
        }
    }
}
