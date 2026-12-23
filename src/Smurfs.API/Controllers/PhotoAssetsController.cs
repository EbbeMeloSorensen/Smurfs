using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Queries registered originals and provenance without accessing the owner's filesystem.
/// </summary>
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public sealed class PhotoAssetsController : BaseApiController
{
    /// <summary>
    /// Returns every registered original for a read-only local integrity check.
    /// </summary>
    [HttpGet("manifest")]
    [ProducesResponseType<IReadOnlyList<PhotoIntegrityAsset>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PhotoIntegrityAsset>>> Manifest(CancellationToken cancellationToken) =>
        Ok(await Mediator.Send(new PhotoAssetManifest(), cancellationToken));

    /// <summary>
    /// Returns the original with the supplied asset ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PhotoAssetDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PhotoAssetDto>> Get(Guid id, CancellationToken cancellationToken) =>
        FindAsync(new PhotoAssetById(id), id != Guid.Empty, cancellationToken);

    /// <summary>
    /// Returns the original with the supplied SHA-256 digest.
    /// </summary>
    [HttpPost("by-hash")]
    [ProducesResponseType<PhotoAssetDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PhotoAssetDto>> ByHash([FromBody] PhotoAssetByHash query, CancellationToken cancellationToken) =>
        FindAsync(query, ValidHash(query.FileHash), cancellationToken);

    /// <summary>
    /// Returns distinct matches ordered by digest, omitting unknown hashes.
    /// </summary>
    [HttpPost("by-hashes")]
    [ProducesResponseType<IReadOnlyList<PhotoAssetDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PhotoAssetDto>>> ByHashes(
        [FromBody] PhotoAssetsByHashes query, CancellationToken cancellationToken)
    {
        if (query.FileHashes is not { Length: <= 500 } || !query.FileHashes.All(ValidHash))
        {
            return BadRequest("Supply at most 500 hexadecimal SHA-256 digests.");
        }

        return Ok(await Mediator.Send(query, cancellationToken));
    }

    /// <summary>
    /// Returns the original occupying a managed repository path.
    /// </summary>
    [HttpPost("by-path")]
    [ProducesResponseType<PhotoAssetDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<PhotoAssetDto>> ByPath([FromBody] PhotoAssetByPath query, CancellationToken cancellationToken) =>
        FindAsync(query, ValidPath(query.RelativePath), cancellationToken);

    /// <summary>
    /// Lists occurrences for the asset, returning an empty array when none are recorded.
    /// </summary>
    [HttpGet("{id:guid}/sources")]
    [ProducesResponseType<IReadOnlyList<PhotoImportSourceDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PhotoImportSourceDto>>> Sources(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return BadRequest();
        }

        return Ok(await Mediator.Send(new PhotoAssetSources(id), cancellationToken));
    }

    /// <summary>
    /// Checks the exact source occurrence without returning its extracted metadata.
    /// </summary>
    [HttpPost("sources/exists")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<ActionResult<bool>> SourceExists([FromBody] PhotoSourceExists query, CancellationToken cancellationToken)
    {
        if (query.SourceId == Guid.Empty || query.PhotoAssetId == Guid.Empty || !ValidPath(query.OriginalRelativePath))
        {
            return BadRequest();
        }

        return Ok(await Mediator.Send(query, cancellationToken));
    }

    private async Task<ActionResult<PhotoAssetDto>> FindAsync(IRequest<PhotoAssetDto?> query, bool valid,
        CancellationToken cancellationToken)
    {
        if (!valid)
        {
            return BadRequest();
        }

        var asset = await Mediator.Send(query, cancellationToken);
        return asset == null ? NotFound() : Ok(asset);
    }

    private static bool ValidHash(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool ValidPath(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Contains(':') && !value.Contains('\0') &&
        !value.Replace('\\', '/').Split('/').Any(part => part is "" or "." or "..");
}
