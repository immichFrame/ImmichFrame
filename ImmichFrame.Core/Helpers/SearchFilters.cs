using ImmichFrame.Core.Immich;
using ImmichFrame.Core.Immich.Client.Models;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Helpers;

/// <summary>The album IDs of an account that go into a search: the ones to show and the ones to leave out.</summary>
public record AlbumIds(IReadOnlyList<Guid> Included, IReadOnlyList<Guid> Excluded)
{
    public static AlbumIds From(IAccountSettings settings) => new(settings.Albums ?? [], settings.ExcludedAlbums ?? []);

    public bool Any => Included.Count > 0 || Excluded.Count > 0;
}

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

    public static IdsFilter? ExcludedAlbums(IReadOnlyCollection<Guid> excludedAlbumIds) =>
        excludedAlbumIds.Count > 0 ? new IdsFilter { None = Ids(excludedAlbumIds) } : null;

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

    /// <param name="albums">The account's albums to send. Immich refuses the whole search over one it cannot read.</param>
    public static SearchFilter ForAccount(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds, AlbumIds albums)
    {
        var filter = new SearchFilter
        {
            TrashedAt = NotTrashed(),
            Visibility = Visibility(settings),
            Type = Types(settings),
            AlbumIds = ExcludedAlbums(albums.Excluded),
            TakenAt = TakenAt(settings),
            Rating = Rating(settings)
        };

        var branches = Branches(settings, tagIds, albums.Included);
        if (branches.Count > 0)
        {
            filter.Or = branches;
        }

        return filter;
    }

    public static bool HasMatchingBranch(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds, AlbumIds albums) =>
        Branches(settings, tagIds, albums.Included).Count > 0;

    private static List<SearchFilterBranch> Branches(IAccountSettings settings, IReadOnlyCollection<Guid> tagIds,
        IReadOnlyCollection<Guid> albumIds)
    {
        var branches = new List<SearchFilterBranch>();
        if (settings.ShowFavorites)
        {
            branches.Add(new SearchFilterBranch { IsFavorite = new BoolFilter { Eq = true } });
        }

        if (albumIds.Count > 0)
        {
            branches.Add(new SearchFilterBranch { AlbumIds = new IdsFilter { Any = Ids(albumIds) } });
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
        var takenAt = new DateFilter();
        var hasTakenFilter = false;
        if (settings.ImagesUntilDate is DateTime until)
        {
            takenAt.Lt = until;
            hasTakenFilter = true;
        }

        DateTime? from = settings.ImagesFromDate
            ?? (settings.ImagesFromDays is int days ? DateTime.Today.AddDays(-days) : null);
        if (from is DateTime after)
        {
            takenAt.Gt = after;
            hasTakenFilter = true;
        }

        return hasTakenFilter ? takenAt : null;
    }

    private static NumberFilterNullable? Rating(IAccountSettings settings) =>
        settings.Rating is int rating ? new NumberFilterNullable { Gte = rating } : null;

    // The generated filter models use List<Guid?>.
    private static List<Guid?> Ids(IEnumerable<Guid> ids) => ids.Select(id => (Guid?)id).ToList();
}
