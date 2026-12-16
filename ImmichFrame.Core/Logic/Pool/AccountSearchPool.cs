using ImmichFrame.Core.Api;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Logic.Pool;

public class AccountSearchPool(IApiCache apiCache, ImmichApi immichApi, IAccountSettings accountSettings) : IAssetPool
{
    public async Task<long> GetAssetCount(CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        var sharedAlbumIds = await ResolveSharedAlbumIds(ct);
        if (SearchFilters.HasConfiguredSource(accountSettings) && !SearchFilters.HasMatchingBranch(accountSettings, tagIds, sharedAlbumIds))
        {
            return 0;
        }

        var filter = SearchFilters.ForAccount(accountSettings, tagIds, sharedAlbumIds);
        return await apiCache.GetOrAddAsync("stats", async () =>
        {
            var stats = await immichApi.SearchAssetStatisticsAsync(new StatisticsSearchDto
            {
                Filter = filter
            }, ct);
            return stats.Total;
        });
    }

    public async Task<IEnumerable<AssetResponseDto>> GetAssets(int requested, CancellationToken ct = default)
    {
        var tagIds = await ResolveTagIds(ct);
        var sharedAlbumIds = await ResolveSharedAlbumIds(ct);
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
    }

    // Albums other users shared with this account. Their assets are not in the account's own
    // library, so a search finds them only through an album filter.
    private async Task<IReadOnlyList<Guid>> ResolveSharedAlbumIds(CancellationToken ct)
    {
        if (!accountSettings.ShowSharedAlbums)
        {
            return [];
        }

        var albums = await apiCache.GetOrAddAsync($"sharedAlbums_{accountSettings.ImmichServerUrl}",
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
