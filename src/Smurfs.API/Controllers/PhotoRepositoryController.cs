using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Authenticates repository discovery and first association. No local paths cross the API.
/// </summary>
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PhotoRepositoryController(IPhotoPairingStore store) : BaseApiController
{
    /// <summary>
    /// Returns the current association or an unpaired state.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PhotoPairing>> Get(CancellationToken token) =>
        Ok(new PhotoPairing(await store.ReadAsync(token)));

    /// <summary>
    /// Initializes or adopts a repository. Only an identical pairing can be replayed.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<PhotoPairing>> Pair(PairPhotoRepository request, CancellationToken token)
    {
        if (request.Repository == null || !PhotoPairing.Valid(request.Repository) ||
            request.ManifestDigest is { } digest && (digest.Length != 64 || !digest.All(Uri.IsHexDigit)))
        {
            return BadRequest();
        }

        return await store.TryPairAsync(request, token) ? Ok(new PhotoPairing(request.Repository)) : Conflict();
    }
}

/// <summary>
/// Rejects stale associations on managed requests, including a catalog swap after the console's initial check.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
internal sealed class RequirePhotoRepositoryAttribute(bool required = true) : ActionFilterAttribute
{
    private bool Required => required;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var present = http.Request.Headers.TryGetValue(PhotoPairing.Header, out var value);
        if (required || present && !context.Filters.OfType<RequirePhotoRepositoryAttribute>().Any(filter => filter.Required))
        {
            var store = http.RequestServices.GetRequiredService<IPhotoPairingStore>();
            if (!Guid.TryParseExact(value.ToString(), "D", out var id) || id == Guid.Empty ||
                (await store.ReadAsync(http.RequestAborted))?.Id != id)
            {
                context.Result = new ConflictObjectResult("Missing or mismatched photo repository identity.");
                return;
            }
        }

        await next();
    }
}
