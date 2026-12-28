using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Immich;
using ImmichFrame.Core.Immich.Client.Models;
using ImmichFrame.Core.Interfaces;
using ImmichFrame.Core.Logic.Pool;
using Moq;
using NUnit.Framework;
using AssetResponseDto = ImmichFrame.Core.Models.AssetResponseDto;
using AlbumResponseDto = ImmichFrame.Core.Models.AlbumResponseDto;
using TagResponseDto = ImmichFrame.Core.Models.TagResponseDto;

namespace ImmichFrame.Core.Tests.Logic.Pool;

[TestFixture]
public class AccountSearchPoolTests
{
    private Mock<IApiCache> _cache;
    private Mock<IImmichApi> _api;
    private Mock<IAccountSettings> _settings;
    private AccountSearchPool _pool;

    [SetUp]
    public void Setup()
    {
        _cache = new Mock<IApiCache>();
        _cache.Setup(c => c.GetOrAddAsync(It.IsAny<string>(), It.IsAny<Func<Task<IReadOnlyList<TagResponseDto>>>>()))
            .Returns<string, Func<Task<IReadOnlyList<TagResponseDto>>>>((_, factory) => factory());
        _cache.Setup(c => c.GetOrAddAsync(It.IsAny<string>(), It.IsAny<Func<Task<long>>>()))
            .Returns<string, Func<Task<long>>>((_, factory) => factory());
        _cache.Setup(c => c.GetOrAddAsync(It.IsAny<string>(), It.IsAny<Func<Task<IReadOnlySet<Guid>>>>()))
            .Returns<string, Func<Task<IReadOnlySet<Guid>>>>((_, factory) => factory());
        _api = new Mock<IImmichApi>();
        _api.Setup(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<AssetResponseDto>());
        _api.Setup(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0L);
        _settings = new Mock<IAccountSettings>();
        _settings.SetupGet(s => s.ImmichServerUrl).Returns("https://photos.example");
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid>());
        _settings.SetupGet(s => s.People).Returns(new List<Guid>());
        _settings.SetupGet(s => s.Tags).Returns(new List<string>());
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid>());
        _pool = new AccountSearchPool(_cache.Object, _api.Object, _settings.Object);
    }

    [Test]
    public async Task GetAssets_WithoutSources_SearchesTheLibrary()
    {
        await _pool.GetAssets(5);

        VerifyRandom(dto =>
            dto.Size == 5 &&
            dto.WithExif == true &&
            dto.WithPeople == true &&
            dto.Filter!.Or == null &&
            dto.Filter.TrashedAt != null &&
            dto.Filter.AlbumIds == null &&
            dto.Filter.Visibility!.In!.Contains(AssetVisibility.Timeline) &&
            !dto.Filter.Visibility.In!.Contains(AssetVisibility.Archive) &&
            dto.Filter.Type!.In!.Contains(AssetTypeEnum.IMAGE) &&
            !dto.Filter.Type.In!.Contains(AssetTypeEnum.VIDEO));
    }

    [Test]
    public async Task GetAssets_ShowVideos_AddsVideoType()
    {
        _settings.SetupGet(s => s.ShowVideos).Returns(true);

        await _pool.GetAssets(1);

        VerifyRandom(dto =>
            dto.Filter!.Type!.In!.Contains(AssetTypeEnum.IMAGE) &&
            dto.Filter.Type.In!.Contains(AssetTypeEnum.VIDEO));
    }

    [Test]
    public async Task GetAssets_ShowArchived_AddsArchiveVisibility()
    {
        _settings.SetupGet(s => s.ShowArchived).Returns(true);

        await _pool.GetAssets(1);

        VerifyRandom(dto =>
            dto.Filter!.Visibility!.In!.Contains(AssetVisibility.Timeline) &&
            dto.Filter.Visibility.In!.Contains(AssetVisibility.Archive));
    }

    [Test]
    public async Task GetAssets_Rating_SetsGte()
    {
        _settings.SetupGet(s => s.Rating).Returns(3);

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.Rating!.Gte == 3);
    }

    [Test]
    public async Task GetAssets_ImagesFromDays_SetsTakenAfter()
    {
        _settings.SetupGet(s => s.ImagesFromDays).Returns(10);
        var expected = DateTime.Today.AddDays(-10);

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.TakenAt!.Gt.HasValue && dto.Filter.TakenAt.Gt.Value.Date == expected.Date);
    }

    [Test]
    public async Task GetAssets_ImagesFromDate_WinsOverFromDays()
    {
        var fromDate = new DateTime(2020, 6, 1);
        _settings.SetupGet(s => s.ImagesFromDate).Returns(fromDate);
        _settings.SetupGet(s => s.ImagesFromDays).Returns(10);

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.TakenAt!.Gt.HasValue && dto.Filter.TakenAt.Gt.Value.Date == fromDate.Date);
    }

    [Test]
    public async Task GetAssets_ImagesUntilDate_SetsTakenBefore()
    {
        var until = new DateTime(2024, 1, 1);
        _settings.SetupGet(s => s.ImagesUntilDate).Returns(until);

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.TakenAt!.Lt.HasValue && dto.Filter.TakenAt.Lt.Value.Date == until.Date);
    }

    [Test]
    public async Task GetAssets_ExcludedAlbums_SentAsNone()
    {
        var excludedAlbumId = Guid.NewGuid();
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid> { excludedAlbumId });

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.AlbumIds!.None!.Contains(excludedAlbumId));
    }

    [Test]
    public async Task GetAssets_EmptyExcludedAlbums_OmitsAlbumFilter()
    {
        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.AlbumIds == null);
    }

    [Test]
    public async Task GetAssets_NullExcludedAlbums_OmitsAlbumFilter()
    {
        _settings.SetupGet(s => s.ExcludedAlbums).Returns((List<Guid>)null!);

        await _pool.GetAssets(1);

        VerifyRandom(dto => dto.Filter!.AlbumIds == null);
    }

    [Test]
    public async Task GetAssets_WithSources_OrsOnlyConfiguredBranches()
    {
        var albumId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var excludedAlbumId = Guid.NewGuid();
        _settings.SetupGet(s => s.ShowFavorites).Returns(true);
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid> { albumId });
        _settings.SetupGet(s => s.People).Returns(new List<Guid> { personId });
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid> { excludedAlbumId });

        await _pool.GetAssets(1);

        VerifyRandom(dto =>
            dto.Filter!.AlbumIds!.None!.Contains(excludedAlbumId) &&
            dto.Filter.Or!.Count == 3 &&
            dto.Filter.Or!.Any(branch => branch.IsFavorite != null && branch.IsFavorite.Eq == true) &&
            dto.Filter.Or!.Any(branch => branch.AlbumIds != null && branch.AlbumIds.Any!.Contains(albumId) && branch.AlbumIds.None == null) &&
            dto.Filter.Or!.Any(branch => branch.PersonIds != null && branch.PersonIds.Any!.Contains(personId)));
    }

    [Test]
    public async Task GetAssets_Tags_MatchFullPathCaseSensitively()
    {
        var match = Guid.NewGuid();
        var wrongCase = Guid.NewGuid();
        var wrongParent = Guid.NewGuid();
        _settings.SetupGet(s => s.Tags).Returns(new List<string> { "Parent/Child" });
        _api.Setup(a => a.GetAllTagsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TagResponseDto>
            {
                new() { Id = match, Value = "Parent/Child" },
                new() { Id = wrongCase, Value = "parent/child" },
                new() { Id = wrongParent, Value = "Other/Child" }
            });

        await _pool.GetAssets(1);

        VerifyRandom(dto =>
            dto.Filter!.Or!.Count == 1 &&
            dto.Filter.Or!.Single().TagIds!.Any!.Contains(match) &&
            !dto.Filter.Or!.Single().TagIds!.Any!.Contains(wrongCase) &&
            !dto.Filter.Or!.Single().TagIds!.Any!.Contains(wrongParent));
    }

    [Test]
    public async Task GetAssets_UnmatchedTagsOnly_DoesNotSearch()
    {
        _settings.SetupGet(s => s.Tags).Returns(new List<string> { "missing" });
        _api.Setup(a => a.GetAllTagsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TagResponseDto>());

        var result = await _pool.GetAssets(5);

        Assert.That(result, Is.Empty);
        _api.Verify(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task GetAssetCount_UsesTheSameFilter()
    {
        _settings.SetupGet(s => s.ShowFavorites).Returns(true);
        _api.Setup(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(12L);

        var count = await _pool.GetAssetCount();

        Assert.That(count, Is.EqualTo(12));
        _api.Verify(a => a.CountAssetsAsync(It.Is<StatisticsSearchDto>(dto =>
            dto.Filter!.Or!.Any(branch => branch.IsFavorite != null && branch.IsFavorite.Eq == true) &&
            dto.Filter.Visibility!.In!.Contains(AssetVisibility.Timeline)
        ), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task GetAssetCount_UnmatchedTagsOnly_IsZeroWithoutStatisticsCall()
    {
        _settings.SetupGet(s => s.Tags).Returns(new List<string> { "missing" });
        _api.Setup(a => a.GetAllTagsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TagResponseDto>());

        var count = await _pool.GetAssetCount();

        Assert.That(count, Is.EqualTo(0));
        _api.Verify(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task GetAssetCount_SameFilter_IsServedFromCache()
    {
        using var cache = new ApiCache(TimeSpan.FromHours(1));
        var pool = new AccountSearchPool(cache, _api.Object, _settings.Object);
        _api.Setup(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(7L);

        Assert.That(await pool.GetAssetCount(), Is.EqualTo(7));
        Assert.That(await pool.GetAssetCount(), Is.EqualTo(7));

        _api.Verify(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task GetAssets_UnreadableExcludedAlbum_SearchesAgainWithoutIt()
    {
        var readable = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid> { readable, unreadable });
        var asset = new AssetResponseDto { Id = Guid.NewGuid() };
        RefuseSearchesNaming(unreadable, otherwise: [asset]);
        SetupReadableAlbums(readable);

        var result = await _pool.GetAssets(5);

        Assert.That(result, Is.EqualTo(new[] { asset }));
        _api.Verify(a => a.SearchRandomAsync(It.Is<RandomSearchDto>(dto =>
            dto.Filter!.AlbumIds!.None!.Contains(readable) && !dto.Filter.AlbumIds.None.Contains(unreadable)
        ), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task GetAssets_UnreadableAlbum_KeepsTheOtherAlbums()
    {
        var readable = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid> { readable, unreadable });
        RefuseSearchesNaming(unreadable, otherwise: []);
        SetupReadableAlbums(readable);

        await _pool.GetAssets(5);

        _api.Verify(a => a.SearchRandomAsync(It.Is<RandomSearchDto>(dto =>
            dto.Filter!.Or!.Single().AlbumIds!.Any!.Contains(readable) && !dto.Filter.Or!.Single().AlbumIds!.Any!.Contains(unreadable)
        ), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task GetAssets_UnreadableAlbum_IsLeftOutOfLaterSearchesWithoutAnotherRefusal()
    {
        var unreadable = Guid.NewGuid();
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid> { unreadable });
        RefuseSearchesNaming(unreadable, otherwise: []);
        SetupReadableAlbums();

        await _pool.GetAssets(5);
        await _pool.GetAssets(5);

        // One refused search, then one search for each call.
        _api.Verify(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Test]
    public async Task GetAssets_OnlyUnreadableAlbums_ReturnsNothingInsteadOfTheLibrary()
    {
        var unreadable = Guid.NewGuid();
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid> { unreadable });
        RefuseSearchesNaming(unreadable, otherwise: [new AssetResponseDto { Id = Guid.NewGuid() }]);
        SetupReadableAlbums();

        var result = await _pool.GetAssets(5);

        Assert.That(result, Is.Empty);
        _api.Verify(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void GetAssets_RefusedWithEveryAlbumReadable_Throws()
    {
        var readable = Guid.NewGuid();
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid> { readable });
        RefuseSearchesNaming(readable, otherwise: []);
        SetupReadableAlbums(readable);

        Assert.ThrowsAsync<ImmichApiException>(() => _pool.GetAssets(5));
        _api.Verify(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void GetAssets_RefusedWithoutAlbums_ThrowsWithoutListingAlbums()
    {
        _api.Setup(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ImmichApiException("POST /search/random", 400, null));

        Assert.ThrowsAsync<ImmichApiException>(() => _pool.GetAssets(5));
        _api.Verify(a => a.GetAllAlbumsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task GetAssets_ReadableAlbums_DoesNotListAlbums()
    {
        _settings.SetupGet(s => s.Albums).Returns(new List<Guid> { Guid.NewGuid() });

        await _pool.GetAssets(5);

        _api.Verify(a => a.GetAllAlbumsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task GetAssetCount_UnreadableExcludedAlbum_CountsWithoutIt()
    {
        var unreadable = Guid.NewGuid();
        _settings.SetupGet(s => s.ExcludedAlbums).Returns(new List<Guid> { unreadable });
        _api.Setup(a => a.CountAssetsAsync(It.IsAny<StatisticsSearchDto>(), It.IsAny<CancellationToken>()))
            .Returns<StatisticsSearchDto, CancellationToken>((dto, _) => dto.Filter!.AlbumIds == null
                ? Task.FromResult(9L)
                : Task.FromException<long>(new ImmichApiException("POST /search/statistics", 400, null)));
        SetupReadableAlbums();

        Assert.That(await _pool.GetAssetCount(), Is.EqualTo(9));
    }

    private void SetupReadableAlbums(params Guid[] ids) =>
        _api.Setup(a => a.GetAllAlbumsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ids.Select(id => new AlbumResponseDto { Id = id }).ToList());

    // Immich's behaviour: a search naming an album the account cannot read is refused as a whole.
    private void RefuseSearchesNaming(Guid albumId, IReadOnlyList<AssetResponseDto> otherwise) =>
        _api.Setup(a => a.SearchRandomAsync(It.IsAny<RandomSearchDto>(), It.IsAny<CancellationToken>()))
            .Returns<RandomSearchDto, CancellationToken>((dto, _) =>
            {
                var named = (dto.Filter!.AlbumIds?.None ?? [])
                    .Concat((dto.Filter.Or ?? []).SelectMany(branch => branch.AlbumIds?.Any ?? []));
                return named.Contains(albumId)
                    ? Task.FromException<IReadOnlyList<AssetResponseDto>>(
                        new ImmichApiException("POST /search/random", 400, "{\"message\":\"Not found or no album.read access\"}"))
                    : Task.FromResult(otherwise);
            });

    private void VerifyRandom(Func<RandomSearchDto, bool> match) =>
        _api.Verify(a => a.SearchRandomAsync(It.Is<RandomSearchDto>(dto => match(dto)), It.IsAny<CancellationToken>()), Times.Once);
}
