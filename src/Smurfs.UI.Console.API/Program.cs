using System.ComponentModel;
using System.Text;
using CommandLine;
using Microsoft.Extensions.Configuration;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API.Authentication;
using Smurfs.UI.Console.API.Verbs;
using CreateOptions = Smurfs.UI.Console.API.Verbs.Create;
using ListOptions = Smurfs.UI.Console.API.Verbs.List;

namespace Smurfs.UI.Console.API;

internal static class Program
{
    private static Task<int> Main(string[] args)
    {
        var transition = args.FirstOrDefault() switch
        {
            "list-sources" => "Use inspect-configuration to review the API, repository and sources.",
            "copy-photos" => "Use inventory-photos for preview. Only authenticated import-photos copies and registers originals.",
            "cleanup-photos" => "Use list-removable-photos for a read-only assessment.",
            "relocate-photo" => "Use relocate-photos --asset-id GUID to preview one original before applying.",
            _ => null
        };
        if (transition != null)
        {
            System.Console.Error.WriteLine($"{args[0]} was retired. {transition}");
            return Task.FromResult((int) PhotoExit.Usage);
        }

        return Parser.Default.ParseArguments(args,
            typeof(Login), typeof(Logout), typeof(CreateOptions), typeof(ListOptions),
            typeof(InspectRecovery), typeof(InventoryPhotos), typeof(ImportPhotos), typeof(ListRemovablePhotos),
            typeof(CheckPhotos), typeof(RelocatePhotos), typeof(InitializeRepository), typeof(ConfigureRepository),
            typeof(AddPhotoSource), typeof(InspectConfiguration), typeof(ResetConfiguration), typeof(UpdateSource),
            typeof(RemoveSource), typeof(SetDefaultSource))
            .MapResult(value => value switch
            {
                Login options => RunAsync(console => console.LoginAsync(options)),
                Logout _ => RunAsync(console => console.LogoutAsync()),
                CreateOptions options => RunAsync(console => console.CreateAsync(options)),
                ListOptions options => RunAsync(console => console.ListAsync(options)),
                InspectRecovery options => InspectAsync(options),
                PhotoSourceOptions options => SourceAsync(options),
                CheckPhotos options => ReviewAsync(options, console => console.CheckAsync(options)),
                RelocatePhotos options => ReviewAsync(options, console => console.RelocateAsync(options)),
                InitializeRepository options => RunAsync(console => console.InitializeRepositoryAsync(options)),
                ConfigureRepository options => RunAsync(console => console.ConfigureRepositoryAsync(options)),
                AddPhotoSource options => RunAsync(console => console.AddSourceAsync(options)),
                InspectConfiguration options => RunAsync(console => console.InspectConfigurationAsync(options)),
                ResetConfiguration options => RunAsync(console => console.ResetConfigurationAsync(options)),
                UpdateSource options => RunAsync(console => console.UpdateSourceAsync(options)),
                RemoveSource options => RunAsync(console => console.RemoveSourceAsync(options)),
                SetDefaultSource options => RunAsync(console => console.SetDefaultSourceAsync(options)),
                _ => Task.FromResult(2)
            }, errors => Task.FromResult(errors.All(error => error.StopsProcessing) ? 0 : 2));
    }

    private static Task<int> InspectAsync(InspectRecovery options)
    {
        if (System.Console.IsOutputRedirected)
        {
            System.Console.OutputEncoding = new UTF8Encoding(false);
        }

        return ApiConsole.InspectRecoveryAsync(options, System.Console.Out, System.Console.Error,
            state => RunAsync(console => console.VerifyRecoveryAsync(state)));
    }

    internal static string? ResolveRoot(string? root, Uri? endpoint = null)
    {
        if (root != null)
        {
            return root;
        }

        using var settings = new ConfigurationManager();
        settings.SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables();
        if (endpoint == null)
        {
            Uri.TryCreate(settings["Api:BaseUrl"], UriKind.Absolute, out endpoint);
        }

        return Environment.GetEnvironmentVariable("PhotoRepository__Root") ??
            (endpoint == null ? null : PhotoProfile.Load(endpoint).Root) ?? settings["PhotoRepository:Root"];
    }

    private static Task<int> ReviewAsync(PhotoReportOptions options, Func<ApiConsole, Task<int>> run)
    {
        if (options.Format is not ("text" or "csv" or "json") ||
            (options is RelocatePhotos ? options.Show is not (null or "all" or "errors") :
                options is CheckPhotos ? options.Show is not (null or "all" or "errors" or "duplicates") :
                options.Show is not (null or "all" or "errors" or "eligible" or "retained" or "directories" or "removable-directories")))
        {
            System.Console.Error.WriteLine("Use --format text, csv or json and a supported --show filter. See the command guide.");
            return Task.FromResult(2);
        }

        if (System.Console.IsOutputRedirected)
        {
            System.Console.OutputEncoding = new UTF8Encoding(options.Format == "csv");
        }

        return RunAsync(run);
    }

    private static Task<int> SourceAsync(PhotoSourceOptions options)
    {
        try
        {
            _ = options.Selection;
            if (options is PhotoPlacementOptions preview)
            {
                _ = PhotoInventoryCommand.Policy(preview);
                if (System.Console.IsOutputRedirected)
                {
                    System.Console.OutputEncoding = new UTF8Encoding(preview.Format == "csv");
                }
            }
        }
        catch (ArgumentException exception)
        {
            System.Console.Error.WriteLine(exception.Message);
            return Task.FromResult(2);
        }

        return options switch
        {
            InventoryPhotos inventory => InventoryAsync(inventory),
            ImportPhotos import => RunAsync(console => console.ImportAsync(import)),
            ListRemovablePhotos cleanup => ReviewAsync(cleanup, console => console.CleanupAsync(cleanup)),
            _ => Task.FromResult(2)
        };
    }

    private static Task<int> InventoryAsync(InventoryPhotos options)
    {
        if (options.SourceId == Guid.Empty || (!options.Repository && options.SourceId.HasValue))
        {
            System.Console.Error.WriteLine("Use --source-id with --repository and a nonempty collection GUID.");
            return Task.FromResult(2);
        }

        try
        {
            Uri? profileAddress = null;
            if (!options.SourceId.HasValue && !Path.IsPathRooted(options.Source))
            {
                using var settings = new ConfigurationManager();
                settings.SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json", optional: true).AddEnvironmentVariables();
                if (Uri.TryCreate(settings["Api:BaseUrl"], UriKind.Absolute, out var address) &&
                    PhotoProfile.Load(address).Resolve(options.Source) is { } binding)
                {
                    profileAddress = address;
                    options.CollectionName = binding.Name;
                    options.Repository = true;
                    options.SourceId = binding.Id;
                    options.Source = binding.Folder;
                }
                else if (!string.IsNullOrEmpty(options.Source))
                {
                    System.Console.Error.WriteLine("Unknown source. Use a configured name or an absolute folder.");
                    return Task.FromResult(2);
                }
            }

            options.RepositoryRoot = ResolveRoot(options.RepositoryRoot, profileAddress);
            if (string.IsNullOrWhiteSpace(options.Source) || !Path.IsPathFullyQualified(options.Source))
            {
                System.Console.Error.WriteLine("Choose a configured source, an absolute folder or set-default-source.");
                return Task.FromResult(2);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            System.Console.Error.WriteLine(exception.Message);
            return Task.FromResult(1);
        }

        return options.Repository
            ? RunAsync(console => console.InventoryAsync(options))
            : PhotoInventoryCommand.PreviewAsync(options, null, System.Console.Out, System.Console.Error);
    }

    private static async Task<int> RunAsync(Func<ApiConsole, Task<int>> operation)
    {
        try
        {
            using var configuration = new ConfigurationManager();
            configuration.SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false)
                .AddEnvironmentVariables();
            if (!Uri.TryCreate(configuration["Api:BaseUrl"], UriKind.Absolute, out var address))
            {
                throw new InvalidOperationException("Configure Api:BaseUrl as an absolute HTTP(S) server URL ending in /.");
            }

            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            {
                BaseAddress = address,
                Timeout = TimeSpan.FromSeconds(30)
            };
            var api = new SmurfsApiClient(http);
            var console = new ApiConsole(api, address, new PlatformTokenStore(), System.Console.In,
                System.Console.Out, System.Console.Error, ReadPassword, System.Console.IsInputRedirected,
                Environment.GetEnvironmentVariable("SMURFS_API_TOKEN"));
            return await operation(console);
        }
        catch (Win32Exception exception)
        {
            System.Console.Error.WriteLine($"Could not access Windows Credential Manager (error {exception.NativeErrorCode}).");
            return 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or OperationCanceledException or PlatformNotSupportedException)
        {
            System.Console.Error.WriteLine(exception is HttpRequestException and not ApiException
                ? "Could not contact the API. Check its address, availability, and HTTPS certificate."
                : exception is OperationCanceledException ? "The API request timed out or was cancelled." : exception.Message);
            return 1;
        }
    }

    private static string? ReadPassword()
    {
        var password = new StringBuilder();
        while (true)
        {
            var key = System.Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                System.Console.Error.WriteLine();
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace && password.Length > 0)
            {
                password.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }
}
