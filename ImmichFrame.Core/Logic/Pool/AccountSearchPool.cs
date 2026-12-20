using ImmichFrame.Core.Api;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Logic.Pool;

public class AccountSearchPool(IApiCache apiCache, ImmichApi immichApi, IAccountSettings accountSettings) : IAssetPool
{
    public Task<long> GetAssetCount(CancellationToken ct = default) =>
        SearchWithSharedAlbumRecovery<long>((tagIds, sharedAlbumIds) =>
        {
            var filter = SearchFilters.ForAccount(accountSettings, tagIds, sharedAlbumIds);
            return apiCache.GetOrAddAsync("stats", async () =>
            {
                var stats = await immichApi.SearchAssetStatisticsAsync(new StatisticsSearchDto
                {
                    Filter = filter
                }, ct);
                return stats.Total;
            });
        }, 0, ct);

    public Task<IEnumerable<AssetResponseDto>> GetAssets(int requested, CancellationToken ct = default) =>
        SearchWithSharedAlbumRecovery<IEnumerable<AssetResponseDto>>(
            async (tagIds, sharedAlbumIds) => await immichApi.SearchRandomAsync(new RandomSearchDto
            {
                Size = requested,
                WithExif = true,
                WithPeople = true,
                Filter = SearchFilters.ForAccount(accountSettings, tagIds, sharedAlbumIds)
            }, ct),
            [], ct);

    // A discovered shared album can be revoked while its id still sits in our cache. Immich then rejects
    // the whole search - configured albums included - because a single albumIds entry lacks album.read
    // access, breaking every source for the account until the cache expires. On failure we rediscover the
    // shared albums and retry once, but only when the set actually changed (the revoked album fell out);
    // otherwise the error was something else and we rethrow it unchanged.
    private async Task<T> SearchWithSharedAlbumRecovery<T>(
        Func<IReadOnlyList<Guid>, IReadOnlyList<Guid>, Task<T>> search, T empty, CancellationToken ct)
    {
        var tagIds = await ResolveTagIds(ct);
        var sharedAlbumIds = await ResolveSharedAlbumIds(ct);
        if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, sharedAlbumIds))
        {
            return empty;
        }

        try
        {
            return await search(tagIds, sharedAlbumIds);
        }
        catch (ApiException) when (accountSettings.ShowSharedAlbums && sharedAlbumIds.Count > 0)
        {
            InvalidateSharedAlbums();
            var refreshed = await ResolveSharedAlbumIds(ct);
            if (refreshed.Count == sharedAlbumIds.Count && refreshed.All(sharedAlbumIds.Contains))
            {
                throw;
            }

            if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, refreshed))
            {
                return empty;
            }

            return await search(tagIds, refreshed);
        }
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

    private async Task<IReadOnlyList<Guid>> ResolveSharedAlbumIds(CancellationToken ct)
    {
        if (!accountSettings.ShowSharedAlbums)
        {
            return [];
        }

        var sharedAlbums = await apiCache.GetOrAddAsync(SharedAlbumsCacheKey,
            () => immichApi.GetAllAlbumsAsync(null, null, null, true, null, ct));
        return sharedAlbums.Select(album => album.Id).ToList();
    }

    private void InvalidateSharedAlbums() => apiCache.Remove(SharedAlbumsCacheKey);

    private string SharedAlbumsCacheKey => $"sharedAlbums_{accountSettings.ImmichServerUrl}";
}
