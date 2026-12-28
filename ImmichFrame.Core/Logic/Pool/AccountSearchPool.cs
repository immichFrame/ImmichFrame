using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Immich;
using ImmichFrame.Core.Immich.Client.Models;
using ImmichFrame.Core.Interfaces;
using Microsoft.Extensions.Logging;
using AssetResponseDto = ImmichFrame.Core.Models.AssetResponseDto;

namespace ImmichFrame.Core.Logic.Pool;

public class AccountSearchPool(IApiCache apiCache, IImmichApi immichApi, IAccountSettings accountSettings,
    ILogger<AccountSearchPool>? logger = null) : IAssetPool
{
    // 0 until Immich refuses a search. Each refusal moves to a new cache key, so the album list is read fresh.
    private int _albumListVersion;

    public async Task<long> GetAssetCount(CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        return await WithReadableAlbums(async albums =>
        {
            if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, albums))
            {
                return 0;
            }

            var filter = SearchFilters.ForAccount(accountSettings, tagIds, albums);
            return await apiCache.GetOrAddAsync("stats", () =>
                immichApi.CountAssetsAsync(new StatisticsSearchDto { Filter = filter }, ct));
        }, ct);
    }

    public async Task<IEnumerable<AssetResponseDto>> GetAssets(int requested, CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        return await WithReadableAlbums<IEnumerable<AssetResponseDto>>(async albums =>
        {
            if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, albums))
            {
                return [];
            }

            return await immichApi.SearchRandomAsync(new RandomSearchDto
            {
                Size = requested,
                WithExif = true,
                WithPeople = true,
                Filter = SearchFilters.ForAccount(accountSettings, tagIds, albums)
            }, ct);
        }, ct);
    }

    /// <summary>
    /// Runs a search with the account's albums. Immich answers 400 to a whole search when one album in
    /// it is deleted or no longer shared with the account, whether the album is shown or excluded. On a
    /// 400 the search runs once more with only the albums the account can read.
    /// </summary>
    private async Task<T> WithReadableAlbums<T>(Func<AlbumIds, Task<T>> search, CancellationToken ct)
    {
        var configured = AlbumIds.From(accountSettings);
        if (!configured.Any)
        {
            return await search(configured);
        }

        var albums = await ReadableAlbums(configured, ct);
        try
        {
            return await search(albums);
        }
        catch (ImmichApiException e) when (e.StatusCode == 400)
        {
            Interlocked.Increment(ref _albumListVersion);
            var readable = await ReadableAlbums(configured, ct);
            if (readable.Included.Count == albums.Included.Count && readable.Excluded.Count == albums.Excluded.Count)
            {
                // Every album sent is readable: the 400 has another cause.
                throw;
            }

            return await search(readable);
        }
    }

    private async Task<AlbumIds> ReadableAlbums(AlbumIds configured, CancellationToken ct)
    {
        var version = Volatile.Read(ref _albumListVersion);
        if (version == 0)
        {
            return configured;
        }

        // Cached like the tags, so an album that becomes readable again is picked up at the next refresh.
        var readable = await apiCache.GetOrAddAsync($"readableAlbums_{version}", async () =>
        {
            IReadOnlySet<Guid> ids = (await immichApi.GetAllAlbumsAsync(ct)).Select(album => album.Id).ToHashSet();
            var unreadable = configured.Included.Concat(configured.Excluded).Where(id => !ids.Contains(id)).ToList();
            if (unreadable.Count > 0)
            {
                logger?.LogWarning(
                    "Ignoring albums the account on {ImmichServerUrl} cannot read (deleted or no longer shared): {AlbumIds}. Remove them from Albums and ExcludedAlbums.",
                    accountSettings.ImmichServerUrl, string.Join(", ", unreadable));
            }

            return ids;
        });

        return new AlbumIds(
            configured.Included.Where(readable.Contains).ToList(),
            configured.Excluded.Where(readable.Contains).ToList());
    }

    private async Task<IReadOnlyList<Guid>> ResolveTagIds(CancellationToken ct)
    {
        if (accountSettings.Tags is not { Count: > 0 } values)
        {
            return [];
        }

        var allTags = await apiCache.GetOrAddAsync($"allTags_{accountSettings.ImmichServerUrl}",
            () => immichApi.GetAllTagsAsync(ct));
        var tagValueToTag = allTags.ToDictionary(t => t.Value);
        return values
            .Where(tagValueToTag.ContainsKey)
            .Select(value => tagValueToTag[value].Id)
            .ToList();
    }
}
