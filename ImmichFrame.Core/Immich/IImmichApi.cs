using ImmichFrame.Core.Immich.Client.Models;
using AssetResponseDto = ImmichFrame.Core.Models.AssetResponseDto;
using AlbumResponseDto = ImmichFrame.Core.Models.AlbumResponseDto;
using AssetFaceResponseDto = ImmichFrame.Core.Models.AssetFaceResponseDto;
using TagResponseDto = ImmichFrame.Core.Models.TagResponseDto;

namespace ImmichFrame.Core.Immich;

/// <summary>
/// The Immich endpoints ImmichFrame uses. Responses are mapped to ImmichFrame's own models, so the
/// generated client (see <c>Immich/Client</c>) stays an implementation detail of <see cref="ImmichApi"/>.
/// Request bodies use the generated search DTOs, which mirror Immich's search filter API one to one.
/// </summary>
/// <remarks>Every method throws <see cref="ImmichApiException"/> when Immich answers with a non-success status.</remarks>
public interface IImmichApi
{
    /// <summary>The Immich API base URL, e.g. <c>https://photos.example/api</c>.</summary>
    string BaseUrl { get; }

    Task<ImmichServerVersion> GetServerVersionAsync(CancellationToken ct = default);

    Task<AssetResponseDto> GetAssetInfoAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<AssetFaceResponseDto>> GetFacesAsync(Guid assetId, CancellationToken ct = default);

    /// <summary>The albums that contain the asset.</summary>
    Task<IReadOnlyList<AlbumResponseDto>> GetAlbumsForAssetAsync(Guid assetId, CancellationToken ct = default);

    /// <summary>The albums the account can read: its own and the ones shared with it.</summary>
    Task<IReadOnlyList<AlbumResponseDto>> GetAllAlbumsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TagResponseDto>> GetAllTagsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AssetResponseDto>> SearchRandomAsync(RandomSearchDto request, CancellationToken ct = default);

    /// <summary>The number of assets matching the search.</summary>
    Task<long> CountAssetsAsync(StatisticsSearchDto request, CancellationToken ct = default);

    Task<IReadOnlyList<ImmichMemory>> SearchMemoriesAsync(DateOnly day, MemoryType type, CancellationToken ct = default);

    /// <summary>The preview-size image of an asset, with Immich's edits (crop, rotation) applied.</summary>
    Task<ImmichFileResponse> GetAssetPreviewAsync(Guid id, CancellationToken ct = default);

    /// <summary>The video stream of an asset. Pass the client's Range header through for partial content.</summary>
    Task<ImmichFileResponse> PlayAssetVideoAsync(Guid id, string? rangeHeader = null, CancellationToken ct = default);
}

public record ImmichServerVersion(int Major, int Minor, int Patch, int? Prerelease)
{
    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

public record ImmichMemory(MemoryType? Type, int? Year, IReadOnlyList<AssetResponseDto> Assets);

/// <summary>
/// A binary response from Immich. Owns the underlying HTTP response: dispose it once the stream has been read.
/// </summary>
public sealed class ImmichFileResponse(
    int statusCode,
    Stream stream,
    string? contentType,
    string? contentRange,
    long? contentLength,
    IDisposable? owner = null) : IDisposable
{
    public int StatusCode { get; } = statusCode;
    public Stream Stream { get; } = stream;
    public string? ContentType { get; } = contentType;
    public string? ContentRange { get; } = contentRange;
    public long? ContentLength { get; } = contentLength;

    public void Dispose()
    {
        Stream.Dispose();
        owner?.Dispose();
    }
}
