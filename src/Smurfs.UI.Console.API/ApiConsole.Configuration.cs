using System.ComponentModel;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API.Verbs;

namespace Smurfs.UI.Console.API;

internal sealed partial class ApiConsole
{
    private int Usage(string message)
    {
        error.WriteLine(message);
        return 2;
    }

    private bool Pending(PhotoProfile profile)
    {
        var pending = false;
        foreach (var root in new[] { profile.Root, Program.ResolveRoot(null, address) }.Distinct())
        {
            if (root == null)
            {
                continue;
            }

            foreach (var file in new[] { ".smurfs-import.json", ".smurfs-pairing.json", ".smurfs-import.lock",
                ".smurfs/batch.json", ".smurfs/import.json", ".smurfs/relocation.json", ".smurfs/repository.lock" })
            {
                var path = Path.Combine(root, file);
                if (Path.Exists(path))
                {
                    error.WriteLine($"Pending or active work at {path}. Finish recovery before changing these settings.");
                    pending = true;
                }
            }
        }

        return pending;
    }

    public Task<int> InspectConfigurationAsync(InspectConfiguration options)
    {
        var profile = PhotoProfile.Load(address);
        var root = Program.ResolveRoot(null, address);
        var origin = Environment.GetEnvironmentVariable("PhotoRepository__Root") != null ? "PhotoRepository__Root" :
            profile.Root != null ? "saved profile" : root != null ? "appsettings.json" : "none";
        var apiOrigin = Environment.GetEnvironmentVariable("Api__BaseUrl") != null ? "Api__BaseUrl" : "appsettings.json";
        var directoryOrigin = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMURFS_PHOTO_CONFIG_DIR"))
            ? "platform default" : "SMURFS_PHOTO_CONFIG_DIR";
        output.WriteLine($"API  {address}  ({apiOrigin})");
        output.WriteLine($"Configuration directory  {Path.GetDirectoryName(PhotoProfile.ProfilePath(address))}  ({directoryOrigin})");
        output.WriteLine($"Repository  {root ?? "(not configured)"}  ({origin})");
        output.WriteLine($"Saved root  {profile.Root ?? "(none)"}");
        string saved;
        try
        {
            saved = string.IsNullOrWhiteSpace(tokenStore.Read(address)) ? "absent" : "present";
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            saved = "unavailable";
        }

        output.WriteLine($"Saved login  {saved}");
        output.WriteLine($"SMURFS_API_TOKEN override  {(string.IsNullOrWhiteSpace(environmentToken) ? "absent" : "present (takes precedence)")}");
        output.WriteLine($"Default source  {profile.DefaultSource ?? "(none)"}");
        var conflicts = false;
        foreach (var source in profile.Sources)
        {
            var marker = profile.Resolve("") == source ? " (default)" : "";
            output.WriteLine($"{source.Name}{marker}  {source.Folder}  {source.Id}");
            if (root != null && PhotoProfile.Overlaps(root, source.Folder))
            {
                output.WriteLine($"Conflict with repository  {source.Folder} and {root}");
                conflicts = true;
            }

            foreach (var other in profile.Conflicts(source.Folder, source.Id).Where(other => source.Id.CompareTo(other.Id) < 0))
            {
                output.WriteLine($"Overlapping sources  {source.Folder} and {other.Folder}. Use update-source or remove-source.");
                conflicts = true;
            }
        }

        output.WriteLine($"Pending work detected  {Pending(profile)}");
        if (root != null)
        {
            try
            {
                output.WriteLine($"Local repository ID (unchecked)  {RepositoryMarker.Read(root)?.Id.ToString() ?? "(unpaired)"}");
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                output.WriteLine($"Local marker unavailable  {exception.Message}");
                return Task.FromResult(1);
            }
        }

        if (!options.Online)
        {
            output.WriteLine("Offline inspection. Login and catalog identity unchecked.");
            return Task.FromResult(conflicts ? 1 : 0);
        }

        return RunAuthenticatedAsync(async () =>
        {
            if (root == null)
            {
                return Usage("Configure a repository first.");
            }

            await VerifyPairingAsync(root);
            output.WriteLine($"Verified repository ID  {api.ExpectedRepositoryId}");
            var collections = await api.ListPhotoSourcesAsync();
            foreach (var source in profile.Sources)
            {
                CheckCollection(collections, source.Name, source.Id);
            }

            return conflicts ? 1 : 0;
        });
    }

    private static void CheckCollection(IEnumerable<PhotoCollection> collections, string name, Guid id)
    {
        var current = collections.SingleOrDefault(item => item.Id == id);
        if (current == null)
        {
            throw new InvalidDataException("This API does not recognize the configured collection. Check the database and source ID.");
        }

        if (current.Name != name)
        {
            throw new InvalidDataException($"Catalog name changed for {id}. Reconnect with update-source --name \"{name}\" --new-name \"{current.Name}\".");
        }
    }

    public Task<int> ResetConfigurationAsync(ResetConfiguration _)
    {
        var profile = PhotoProfile.Load(address);
        if (Pending(profile))
        {
            return Task.FromResult(1);
        }

        profile.Save(address, reset: true);
        output.WriteLine($"Cleared saved photo settings for {address}. Login and environment overrides remain unchanged.");
        var effective = Program.ResolveRoot(null, address);
        output.WriteLine($"Effective repository  {effective ?? "(not configured)"}  " +
            (Environment.GetEnvironmentVariable("PhotoRepository__Root") != null ? "(PhotoRepository__Root)" :
                effective == null ? "" : "(appsettings.json)"));
        return Task.FromResult(0);
    }

    public Task<int> SetDefaultSourceAsync(SetDefaultSource options)
    {
        var profile = PhotoProfile.Load(address);
        var binding = profile.Find(options.Name);
        if (options.Clear ? options.Name != null : binding == null)
        {
            return Task.FromResult(Usage("Choose one configured --name or --clear."));
        }

        profile.DefaultSource = binding?.Name;
        profile.DefaultCleared = options.Clear;
        profile.Save(address);
        return Task.FromResult(0);
    }

    public Task<int> RemoveSourceAsync(RemoveSource options)
    {
        var profile = PhotoProfile.Load(address);
        var binding = profile.Find(options.Name);
        if (binding == null)
        {
            return Task.FromResult(Usage("Unknown source. Check inspect-configuration."));
        }

        if (Pending(profile))
        {
            return Task.FromResult(1);
        }

        if (profile.Resolve("") == binding)
        {
            profile.DefaultSource = null;
            profile.DefaultCleared = true;
        }

        profile.Sources.Remove(binding);
        profile.Save(address);
        output.WriteLine($"Removed local binding for {binding.Name}. Catalog ID {binding.Id} retained.");
        return Task.FromResult(0);
    }

    public Task<int> AddSourceAsync(AddPhotoSource options) =>
        BindAsync(options.Name, options.Folder, options.SourceId, null, false);

    public Task<int> UpdateSourceAsync(UpdateSource options) =>
        BindAsync(options.Name, options.Folder, null, options.NewName, true);

    private Task<int> BindAsync(string name, string? folder, Guid? id, string? newName, bool update) => RunAuthenticatedAsync(async () =>
    {
        var root = Program.ResolveRoot(null, address);
        var profile = PhotoProfile.Load(address);
        var existing = profile.Find(name);
        if (!PhotoCollections.ValidName(name) || id == Guid.Empty || string.IsNullOrWhiteSpace(root) ||
            (newName != null && !PhotoCollections.ValidName(newName)) ||
            (folder != null && !Path.IsPathFullyQualified(folder)) ||
            (update && (existing == null || (folder == null && newName == null))))
        {
            return Usage("Check the configured repository, source name and absolute folder. Updates require --folder or --new-name.");
        }

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder ?? existing!.Folder));
        if (!update && existing != null && (existing.Folder != path || id.HasValue && id != existing.Id))
        {
            return Usage("Already bound. Use update-source to change the folder.");
        }

        if (newName != null && profile.Find(newName) is { } taken && taken != existing ||
            id.HasValue && profile.Sources.Any(s => s.Id == id && s != existing))
        {
            return Usage("Source name or ID already bound. Check inspect-configuration --online.");
        }

        if (profile.Conflicts(path, existing?.Id).FirstOrDefault() is { } overlap)
        {
            return Usage($"Overlapping sources are not allowed. {path} overlaps {overlap.Folder}.");
        }

        if (update && Pending(profile))
        {
            return 1;
        }

        new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator()).ValidateSource(path);
        if (profile.Root != null && PhotoProfile.Overlaps(profile.Root, path))
        {
            return Usage("The folder overlaps the saved repository.");
        }

        await VerifyPairingAsync(root);
        PhotoCollection result;
        if (existing == null)
        {
            result = await api.NamePhotoSourceAsync(new NamePhotoCollection(name, id));
        }
        else
        {
            var collections = await api.ListPhotoSourcesAsync();
            var remote = collections.SingleOrDefault(item => item.Id == existing.Id);
            if (remote != null && remote.Name == newName && existing.Name != newName)
            {
                result = remote;
            }
            else
            {
                CheckCollection(collections, existing.Name, existing.Id);
                if (update && path == existing.Folder && (newName == null || newName == existing.Name))
                {
                    return Usage("Specify a changed name or folder.");
                }

                result = newName == null ? remote! :
                    await api.RenamePhotoSourceAsync(new RenamePhotoCollection(existing.Id, existing.Name, newName));
            }
        }

        if (profile.Sources.Any(s => s.Id == result.Id && s != existing))
        {
            return Usage("This identity already has a binding. Reconnect using update-source.");
        }

        if ((existing == null && profile.Sources.Count == 0 && !profile.DefaultCleared) ||
            (existing != null && profile.Resolve("") == existing))
        {
            profile.DefaultSource = result.Name;
        }

        if (existing != null)
        {
            profile.Sources.Remove(existing);
        }

        profile.Sources.Add(new SourceFolder(result.Name, result.Id, path));
        profile.Save(address);
        output.WriteLine($"{result.Name}{(profile.DefaultSource == result.Name ? " (default)" : "")}  {path}  {result.Id}");
        return 0;
    });
}
