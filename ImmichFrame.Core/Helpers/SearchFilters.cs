using ImmichFrame.Core.Immich;
using ImmichFrame.Core.Immich.Client.Models;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Helpers;

public static class SearchFilters
{
    public static DateFilterNullable NotTrashed() => new NullDateFilter();

    public static EnumFilterAssetVisibility Visibility(IAccountSettings settings)
    {
        var visibilities = new List<AssetVisibility?> { AssetVisibility.Timeline };
        if (settings.ShowArchived)
        {
            visibilities.Add(AssetVisibility.Archive);
        }

        return new EnumFilterAssetVisibility { In = visibilities };
    }

    public static IdsFilter? ExcludedAlbums(IAccountSettings settings)
    {
        if (settings.ExcludedAlbums is not { Count: > 0 } excluded)
        {
            return null;
        }

        return new IdsFilter { None = Ids(excluded) };
    }

    public static EnumFilterAssetType Types(IAccountSettings settings)
    {
        var types = new List<AssetTypeEnum?> { AssetTypeEnum.IMAGE };
        if (settings.ShowVideos)
        {
            types.Add(AssetTypeEnum.VIDEO);
        }

        return new EnumFilterAssetType { In = types };
    }

    public static bool HasConfiguredSource(IAccountSettings settings) =>
        settings.ShowFavorites
        || settings.Albums is { Count: > 0 }
        || settings.People is { Count: > 0 }
        || settings.Tags is { Count: > 0 };

    public static SearchFilter ForAccount(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds)
    {
        var filter = new SearchFilter
        {
            TrashedAt = NotTrashed(),
            Visibility = Visibility(settings),
            Type = Types(settings),
            AlbumIds = ExcludedAlbums(settings),
            TakenAt = TakenAt(settings),
            Rating = Rating(settings)
        };

        var branches = Branches(settings, tagIds);
        if (branches.Count > 0)
        {
            filter.Or = branches;
        }

        return filter;
    }

    public static bool HasMatchingBranch(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds) =>
        Branches(settings, tagIds).Count > 0;

    private static List<SearchFilterBranch> Branches(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds)
    {
        var branches = new List<SearchFilterBranch>();
        if (settings.ShowFavorites)
        {
            branches.Add(new SearchFilterBranch { IsFavorite = new BoolFilter { Eq = true } });
        }

        if (settings.Albums is { Count: > 0 } albums)
        {
            branches.Add(new SearchFilterBranch { AlbumIds = new IdsFilter { Any = Ids(albums) } });
        }

        if (settings.People is { Count: > 0 } people)
        {
            branches.Add(new SearchFilterBranch { PersonIds = new IdsFilter { Any = Ids(people) } });
        }

        if (tagIds.Count > 0)
        {
            branches.Add(new SearchFilterBranch { TagIds = new IdsFilter { Any = Ids(tagIds) } });
        }

        return branches;
    }

    private static DateFilter? TakenAt(IAccountSettings settings)
    {
        var (from, until) = TakenAtWindow(settings);
        var takenAt = new DateFilter();
        var hasTakenFilter = false;
        if (until is DateTime before)
        {
            takenAt.Lt = before;
            hasTakenFilter = true;
        }

        if (from is DateTime after)
        {
            takenAt.Gt = after;
            hasTakenFilter = true;
        }

        return hasTakenFilter ? takenAt : null;
    }

    /// <summary>
    /// The capture-date window configured for an account (ImagesFromDate, or else
    /// ImagesFromDays; and ImagesUntilDate). Both bounds are exclusive, matching the
    /// Gt/Lt filter sent to the Immich search.
    /// </summary>
    public static (DateTime? From, DateTime? Until) TakenAtWindow(IAccountSettings settings)
    {
        DateTime? from = settings.ImagesFromDate
            ?? (settings.ImagesFromDays is int days ? DateTime.Today.AddDays(-days) : null);
        return (from, settings.ImagesUntilDate);
    }

    /// <summary>
    /// Client-side equivalent of the search's TakenAt filter, for asset sources that
    /// do not go through the search endpoint (memories).
    /// </summary>
    public static bool IsWithinTakenAtWindow(IAccountSettings settings, DateTimeOffset takenAt)
    {
        var (from, until) = TakenAtWindow(settings);
        return (from is not DateTime after || takenAt > after)
            && (until is not DateTime before || takenAt < before);
    }

    private static NumberFilterNullable? Rating(IAccountSettings settings) =>
        settings.Rating is int rating ? new NumberFilterNullable { Gte = rating } : null;

    // The generated filter models use List<Guid?>.
    private static List<Guid?> Ids(IEnumerable<Guid> ids) => ids.Select(id => (Guid?)id).ToList();
}
