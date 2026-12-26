using System.Text.Json;
using System.Text.Json.Nodes;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Immich;
using ImmichFrame.Core.Interfaces;
using ImmichFrame.Core.Models;
using Microsoft.Extensions.Caching.Memory;
using MemoryType = ImmichFrame.Core.Immich.Client.Models.MemoryType;

namespace ImmichFrame.Core.Logic.Pool;

public class MemoryAssetsPool(IImmichApi immichApi, IAccountSettings accountSettings) : CachingApiAssetsPool(new DailyApiCache())
{
    protected override async Task<IEnumerable<AssetResponseDto>> LoadAssets(CancellationToken ct = default)
    {
        var searchDate = DateTimeOffset.Now;
        var memories = new List<ImmichMemory>();

        // One request per enabled type, so the server filters out any memory type this client
        // does not know, and a server that rejects one type does not cost the others.
        foreach (var type in EnabledMemoryTypes())
        {
            try
            {
                memories.AddRange(await immichApi.SearchMemoriesAsync(DateOnly.FromDateTime(searchDate.Date), type, ct));
            }
            catch (ImmichApiException ex) when (type != MemoryType.On_this_day && IsUnsupportedTypeError(ex))
            {
                // Older servers reject memory types they don't know (v3.2 has no "birthday").
                // Skip that type instead of losing the on-this-day memories with it.
            }
        }

        var memoryAssets = new List<AssetResponseDto>();
        foreach (var memory in memories)
        {
            var assets = memory.Assets.ToList();

            if (!accountSettings.ShowVideos)
            {
                assets = assets.Where(a => a.Type == AssetTypeEnum.Image).ToList();
            }

            // Memories come from their own endpoint, not the search, so the account's
            // date window has to be applied here. Filtered before the asset-info
            // lookups below, so excluded assets cost no extra API calls.
            assets = assets.Where(a => SearchFilters.IsWithinTakenAtWindow(accountSettings, a.FileCreatedAt)).ToList();

            foreach (var asset in assets)
            {
                if (asset.ExifInfo == null)
                {
                    var assetInfo = await immichApi.GetAssetInfoAsync(asset.Id, ct);
                    asset.ExifInfo = assetInfo.ExifInfo;
                    asset.People = assetInfo.People;
                }

                // A birthday memory's Data.Year is the person's birth year, not the year of the photo.
                var photoYear = memory.Type == MemoryType.Birthday || memory.Year == null
                    ? asset.LocalDateTime.Year
                    : memory.Year.Value;
                var yearsAgo = searchDate.Year - photoYear;
                asset.ExifInfo ??= new ExifResponseDto();
                asset.ExifInfo.Description = $"{yearsAgo} {(yearsAgo == 1 ? "year" : "years")} ago";
            }

            memoryAssets.AddRange(assets);
        }

        return memoryAssets;
    }

    // Only a request-validation failure on the `type` parameter counts. Immich answers those with
    // {"message": "Validation failed", "errors": [{"path": ["type"], ...}]}. Any other 400 (a proxy,
    // a bad date) must propagate: a swallowed error would be cached as "no memories" until midnight.
    private static bool IsUnsupportedTypeError(ImmichApiException ex)
    {
        if (ex.StatusCode != 400 || string.IsNullOrEmpty(ex.Response))
        {
            return false;
        }

        try
        {
            return JsonNode.Parse(ex.Response)?["errors"] is JsonArray errors
                && errors.Any(e => e?["path"] is JsonArray path && path.Count == 1
                    && path[0] is JsonValue value && value.TryGetValue<string>(out var name) && name == "type");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private IEnumerable<MemoryType> EnabledMemoryTypes()
    {
        if (accountSettings.ShowOnThisDayMemories)
        {
            yield return MemoryType.On_this_day;
        }

        if (accountSettings.ShowBirthdayMemories)
        {
            yield return MemoryType.Birthday;
        }
    }
}

class DailyApiCache : ApiCache
{
    public DailyApiCache() : base(() => new MemoryCacheEntryOptions
    {
        AbsoluteExpiration = DateTimeOffset.Now.Date.AddDays(1)
    }
    )
    {
    }
}