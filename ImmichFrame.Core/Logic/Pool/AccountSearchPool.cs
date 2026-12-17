using ImmichFrame.Core.Api;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Logic.Pool;

public class AccountSearchPool(IApiCache apiCache, ImmichApi immichApi, IAccountSettings accountSettings) : IAssetPool
{
    private string SharedAlbumsKey => $"sharedAlbums_{accountSettings.ImmichServerUrl}";

    public async Task<long> GetAssetCount(CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        return await WithSharedAlbums(async sharedAlbumIds =>
        {
            if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, sharedAlbumIds))
            {
                return 0;
            }

            var filter = SearchFilters.ForAccount(accountSettings, tagIds, sharedAlbumIds);
            // The count follows the shared albums it was taken for, so a newly shared album is counted at once.
            var statsKey = sharedAlbumIds.Count == 0 ? "stats" : $"stats_{string.Join(',', sharedAlbumIds.Order())}";
            return await apiCache.GetOrAddAsync(statsKey, async () =>
            {
                var stats = await immichApi.SearchAssetStatisticsAsync(new StatisticsSearchDto
                {
                    Filter = filter
                }, ct);
                return stats.Total;
            });
        }, ct);
    }

    public async Task<IEnumerable<AssetResponseDto>> GetAssets(int requested, CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        return await WithSharedAlbums<IEnumerable<AssetResponseDto>>(async sharedAlbumIds =>
        {
            if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, sharedAlbumIds))
            {
                return [];
            }

            return await immichApi.SearchRandomAsync(new RandomSearchDto
            {
                Size = requested,
                WithExif = true,
                WithPeople = true,
                Filter = SearchFilters.ForAccount(accountSettings, tagIds, sharedAlbumIds)
            }, ct);
        }, ct);
    }

    // Immich answers 400 to a whole search once the account loses access to one album in it,
    // so a cached list naming an album that is no longer shared would stop the account's
    // other sources too. One retry with a fresh list recovers.
    private async Task<T> WithSharedAlbums<T>(Func<IReadOnlyList<Guid>, Task<T>> search, CancellationToken ct)
    {
        var sharedAlbumIds = await ResolveSharedAlbumIds(ct);
        try
        {
            return await search(sharedAlbumIds);
        }
        catch (ApiException e) when (e.StatusCode == 400 && sharedAlbumIds.Count > 0)
        {
            apiCache.Remove(SharedAlbumsKey);
            return await search(await ResolveSharedAlbumIds(ct));
        }
    }

    // Albums other users shared with this account. Their assets are not in the account's own
    // library, so a search finds them only through an album filter.
    private async Task<IReadOnlyList<Guid>> ResolveSharedAlbumIds(CancellationToken ct)
    {
        if (!accountSettings.ShowSharedAlbums)
        {
            return [];
        }

        var albums = await apiCache.GetOrAddAsync(SharedAlbumsKey,
            () => immichApi.GetAllAlbumsAsync(null, null, false, null, null, ct));
        return albums.Select(album => album.Id).ToList();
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
