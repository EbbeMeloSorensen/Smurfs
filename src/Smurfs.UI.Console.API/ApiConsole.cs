using System.Net;
using Smurfs.Application.Smurfs;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API.Authentication;
using Smurfs.UI.Console.API.Verbs;
using CreateOptions = Smurfs.UI.Console.API.Verbs.Create;
using ListUseCase = Smurfs.Application.Smurfs.List;
using ListOptions = Smurfs.UI.Console.API.Verbs.List;

namespace Smurfs.UI.Console.API;

internal sealed partial class ApiConsole(
    SmurfsApiClient api,
    Uri address,
    ITokenStore tokenStore,
    TextReader input,
    TextWriter output,
    TextWriter error,
    Func<string?> readPassword,
    bool inputRedirected,
    string? environmentToken)
{
    public async Task<int> LoginAsync(Login options)
    {
        if (options.PasswordStdin && string.IsNullOrWhiteSpace(options.Email))
        {
            await error.WriteLineAsync("--password-stdin requires --email.");
            return 2;
        }

        if (!options.PasswordStdin && inputRedirected)
        {
            await error.WriteLineAsync("Login requires interactive input, or --email with --password-stdin for scripts.");
            return 1;
        }

        var email = options.Email;
        if (string.IsNullOrWhiteSpace(email))
        {
            await error.WriteAsync("Email: ");
            email = await input.ReadLineAsync();
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            await error.WriteLineAsync("Email is required.");
            return 1;
        }

        if (!options.PasswordStdin)
        {
            await error.WriteAsync("Password: ");
        }

        var password = options.PasswordStdin ? await input.ReadLineAsync() : readPassword();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            await error.WriteLineAsync("Email and password are required.");
            return 1;
        }

        var user = await api.LoginAsync(email.Trim(), password);
        tokenStore.Save(address, api.GetAccessToken());
        await output.WriteLineAsync($"Signed in as {user.DisplayName} ({user.Username}).");
        if (!string.IsNullOrWhiteSpace(environmentToken))
        {
            await error.WriteLineAsync("Login saved. Commands currently use the SMURFS_API_TOKEN override.");
        }

        return 0;
    }

    public async Task<int> LogoutAsync()
    {
        tokenStore.Delete(address);
        await output.WriteLineAsync("Saved login removed for this API address.");
        if (!string.IsNullOrWhiteSpace(environmentToken))
        {
            await error.WriteLineAsync("SMURFS_API_TOKEN remains active until you unset it in your shell or script.");
        }

        return 0;
    }

    public Task<int> InitializeRepositoryAsync(InitializeRepository options) =>
        SaveRepositoryAsync(options.Root, true, false, options.Name);

    public Task<int> ConfigureRepositoryAsync(ConfigureRepository options) =>
        SaveRepositoryAsync(options.Root, false, options.Adopt, null);

    private Task<int> SaveRepositoryAsync(string root, bool initialize, bool adopt, string? name) => RunAuthenticatedAsync(async () =>
    {
        var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
        var profile = PhotoProfile.Load(address);
        if (profile.Root != null && !string.Equals(Path.GetFullPath(root), profile.Root, StringComparison.Ordinal) && Pending(profile))
        {
            return 1;
        }

        foreach (var binding in profile.Sources)
        {
            storage.ValidateSource(binding.Folder);
            if (profile.Conflicts(binding.Folder, binding.Id).Any())
            {
                return Usage("Resolve overlapping sources before selecting a repository. See inspect-configuration.");
            }
        }

        if (initialize || adopt)
        {
            var current = (await api.GetPhotoPairingAsync()).Repository;
            using var lease = storage.OpenRelocationLease();
            string? digest = null;
            if (initialize && current == null && (await api.GetPhotoManifestAsync()).Count != 0)
            {
                throw new InvalidDataException("This catalog contains managed originals. Verify the legacy repository before adoption.");
            }

            if (adopt)
            {
                var assets = await api.GetPhotoManifestAsync();
                if (assets.Count == 0 || PhotoInventoryCommand.Check(root, assets, output, true) != 0)
                {
                    throw new InvalidDataException("Adoption requires a nonempty catalog and a clean integrity check.");
                }

                digest = PairPhotoRepository.Fingerprint(assets);
            }

            await RepositoryMarker.EstablishAsync(root, address, name, current, digest, request => api.PairPhotoRepositoryAsync(request));
        }

        await VerifyPairingAsync(root);
        profile.Root = Path.GetFullPath(root);
        profile.Save(address);
        output.WriteLine($"Repository saved for {address}  {profile.Root}");
        output.WriteLine($"Verified repository ID  {api.ExpectedRepositoryId}");
        return 0;
    });

    private async Task VerifyPairingAsync(string root)
    {
        var local = RepositoryMarker.Read(root) ??
            throw new InvalidDataException("Missing repository marker. Initialize an empty repository or explicitly adopt verified legacy originals.");
        if ((await api.GetPhotoPairingAsync()).Repository?.Id != local.Id)
        {
            throw new InvalidDataException("The repository identity does not match the API catalog.");
        }

        api.ExpectedRepositoryId = local.Id;
    }

    private async Task ValidateCollectionAsync(string name, Guid id) =>
        CheckCollection(await api.ListPhotoSourcesAsync(), name, id);

    public Task<int> RelocateAsync(RelocatePhotos options)
    {
        var root = Program.ResolveRoot(options.RepositoryRoot, address);
        try
        {
            options.Selection.Validate();
        }
        catch (ArgumentException exception)
        {
            return Task.FromResult(Usage(exception.Message));
        }

        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
        {
            error.WriteLine("Specify an absolute local repository root.");
            return Task.FromResult(2);
        }

        return RunAuthenticatedAsync(async () =>
        {
            await VerifyPairingAsync(root);
            return await PhotoInventoryCommand.RelocateAsync(root, api.ExpectedRepositoryId!.Value, address, options, api, output, error);
        });
    }

    public Task<int> CheckAsync(CheckPhotos options)
    {
        var root = Program.ResolveRoot(options.RepositoryRoot, address);
        if (string.IsNullOrWhiteSpace(root))
        {
            error.WriteLine("Specify --repository-root or configure PhotoRepository:Root.");
            return Task.FromResult(2);
        }

        return RunAuthenticatedAsync(async () =>
        {
            if (options.Legacy)
            {
                if (RepositoryMarker.Read(root) != null || (await api.GetPhotoPairingAsync()).Repository != null)
                {
                    throw new InvalidDataException("Legacy assessment requires an unpaired directory and catalog.");
                }

                error.WriteLine("Legacy assessment only. Repository identity is unchecked.");
            }
            else
            {
                await VerifyPairingAsync(root);
            }

            return PhotoInventoryCommand.Check(root, await api.GetPhotoManifestAsync(), output, options: options, error: error);
        });
    }

    public Task<int> ImportAsync(ImportPhotos options) => WithSourceAsync(options, (source, id, root) =>
        PhotoInventoryCommand.ImportAsync(source, id, root, address, api, output, error, options));

    public Task<int> CleanupAsync(ListRemovablePhotos options) => WithSourceAsync(options, async (source, id, root) =>
        PhotoInventoryCommand.Assess(source, id, root, await api.GetCleanupManifestAsync(id), output, error, options));

    private Task<int> WithSourceAsync(PhotoSourceOptions options, Func<string, Guid, string, Task<int>> run)
    {
        var root = Program.ResolveRoot(options.RepositoryRoot, address);
        var profile = PhotoProfile.Load(address);
        var binding = options.SourceId.HasValue ? null : profile.Resolve(options.Source);
        var source = binding?.Folder ?? options.Source;
        var id = binding?.Id ?? options.SourceId;
        if (!id.HasValue || id == Guid.Empty || string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(source))
        {
            error.WriteLine("Choose a configured source with add-source or supply a folder, --source-id and a repository root.");
            return Task.FromResult(2);
        }

        return RunAuthenticatedAsync(async () =>
        {
            if (!Path.IsPathFullyQualified(source) || profile.Conflicts(source, id).Any() ||
                profile.Sources.Any(item => item.Id == id && profile.Conflicts(item.Folder, id).Any()))
            {
                return Usage("Require an absolute source without overlapping bindings. Check inspect-configuration.");
            }

            await VerifyPairingAsync(root);
            if (binding != null)
            {
                await ValidateCollectionAsync(binding.Name, binding.Id);
            }

            if (options is ImportPhotos import)
            {
                import.CollectionName = binding?.Name;
            }

            return await run(source, id.Value, root);
        });
    }

    public Task<int> InventoryAsync(InventoryPhotos options) => RunAuthenticatedAsync(async () =>
    {
        if (options.RepositoryRoot != null)
        {
            await VerifyPairingAsync(options.RepositoryRoot);
        }
        else if (options.CollectionName != null)
        {
            throw new InvalidDataException("Configure the repository before using a named collection.");
        }

        if (options.CollectionName != null && options.SourceId is { } id)
        {
            await ValidateCollectionAsync(options.CollectionName, id);
        }

        return await PhotoInventoryCommand.PreviewAsync(options, api, output, error);
    });

    public Task<int> ListAsync(ListOptions options) => RunAuthenticatedAsync(async () =>
    {
        var result = await new ListUseCase.Handler(api).Handle(new ListUseCase.Query
        {
            Params = new SmurfParams { PageNumber = options.Page, PageSize = options.PageSize }
        }, CancellationToken.None);
        if (!result.IsSuccess)
        {
            await error.WriteLineAsync(result.Error);
            return 1;
        }

        var page = result.Value;
        await output.WriteLineAsync($"Smurfs (page {page.CurrentPage}, {page.TotalPages} total pages, {page.TotalCount} rows):");
        foreach (var smurf in page)
        {
            await output.WriteLineAsync($" {smurf.Name}");
        }

        return 0;
    });

    public Task<int> CreateAsync(CreateOptions options) => RunAuthenticatedAsync(async () =>
    {
        try
        {
            await api.CreateSmurfAsync(options.Name);
        }
        catch (Exception exception) when (exception is not ApiException &&
            exception is HttpRequestException or IOException or OperationCanceledException)
        {
            await error.WriteLineAsync("Creation outcome is unknown. Check the list before trying again; the request was not retried.");
            return 1;
        }

        await output.WriteLineAsync($"Smurf: \"{options.Name}\" created successfully.");
        return 0;
    });

    private async Task<int> RunAuthenticatedAsync(Func<Task<int>> operation)
    {
        var token = string.IsNullOrWhiteSpace(environmentToken) ? tokenStore.Read(address) : environmentToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            await error.WriteLineAsync("Not signed in. Run login first, or supply SMURFS_API_TOKEN.");
            return 1;
        }

        api.UseAccessToken(token);
        try
        {
            return await operation();
        }
        catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            await error.WriteLineAsync("Authentication expired or was rejected. Run login again, or replace SMURFS_API_TOKEN if you use it.");
            return 1;
        }
    }
}
