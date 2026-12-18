using Moq;
using NUnit.Framework;
using ImmichFrame.Core.Api;
using ImmichFrame.Core.Interfaces;
using ImmichFrame.Core.Logic.AccountSelection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImmichFrame.Core.Tests.Logic.AccountSelection
{
    [TestFixture]
    public class TotalAccountImagesSelectionStrategyTests
    {
        private Mock<IAssetAccountTracker> _mockTracker;

        [SetUp]
        public void Setup()
        {
            _mockTracker = new Mock<IAssetAccountTracker>();
            _mockTracker
                .Setup(t => t.RecordAssetLocation(It.IsAny<IAccountImmichFrameLogic>(), It.IsAny<Guid>()))
                .ReturnsAsync(true);
            _mockTracker
                .Setup(t => t.AccountsFor(It.IsAny<Guid>()))
                .Returns(new List<IAccountImmichFrameLogic>());
        }

        private static ApiException Refused(int status = 400) =>
            new("refused", status, "{\"message\":\"Not found or no asset.view access\"}",
                new Dictionary<string, IEnumerable<string>>(), null);

        private void TrackerNames(params IAccountImmichFrameLogic[] accounts) =>
            _mockTracker.Setup(t => t.AccountsFor(It.IsAny<Guid>())).Returns(accounts.ToList());

        [Test]
        public async Task ForAsset_TrackedAccountServesAsset_OtherAccountsAreNotAsked()
        {
            var account1 = CreateAccount(1, []);
            var account2 = CreateAccount(1, []);
            var strategy = CreateStrategy(account1.Object, account2.Object);
            TrackerNames(account2.Object);
            var asked = new List<IAccountImmichFrameLogic>();

            var result = await strategy.ForAsset(Guid.NewGuid(), account =>
            {
                asked.Add(account);
                return Task.FromResult("ok");
            });

            Assert.That(result, Is.EqualTo("ok"));
            Assert.That(asked, Is.EqualTo(new[] { account2.Object }));
        }

        [Test]
        public async Task ForAsset_TrackedAccountFailsAsynchronously_FallsBackToNextAccount()
        {
            var account1 = CreateAccount(1, []);
            var account2 = CreateAccount(1, []);
            var strategy = CreateStrategy(account1.Object, account2.Object);
            // A false positive: the tracker names account1, but only account2 can see the asset.
            TrackerNames(account1.Object, account2.Object);

            var result = await strategy.ForAsset(Guid.NewGuid(), async account =>
            {
                await Task.Yield();
                if (account == account1.Object) throw Refused();
                return "ok";
            });

            Assert.That(result, Is.EqualTo("ok"));
        }

        [Test]
        public async Task ForAsset_AssetUnknownToTracker_TriesEveryAccount()
        {
            var account1 = CreateAccount(1, []);
            var account2 = CreateAccount(1, []);
            var strategy = CreateStrategy(account1.Object, account2.Object);

            var result = await strategy.ForAsset(Guid.NewGuid(), account =>
                account == account2.Object ? Task.FromResult("ok") : Task.FromException<string>(Refused()));

            Assert.That(result, Is.EqualTo("ok"));
        }

        [Test]
        public async Task ForAsset_TrackerNamesRemovedAccount_RemovedAccountIsNotAsked()
        {
            var current = CreateAccount(1, []);
            var removed = CreateAccount(1, []);
            var strategy = CreateStrategy(current.Object);
            TrackerNames(removed.Object);
            var asked = new List<IAccountImmichFrameLogic>();

            await strategy.ForAsset(Guid.NewGuid(), account =>
            {
                asked.Add(account);
                return Task.FromResult("ok");
            });

            Assert.That(asked, Is.EqualTo(new[] { current.Object }));
        }

        [Test]
        public void ForAsset_EveryAccountFails_ThrowsTheLikelyAccountsError()
        {
            var account1 = CreateAccount(1, []);
            var account2 = CreateAccount(1, []);
            var strategy = CreateStrategy(account1.Object, account2.Object);
            TrackerNames(account2.Object);

            var thrown = Assert.ThrowsAsync<ApiException>(() => strategy.ForAsset(Guid.NewGuid(), account =>
                Task.FromException<string>(Refused(account == account2.Object ? 416 : 400))));

            Assert.That(thrown!.StatusCode, Is.EqualTo(416));
        }

        [Test]
        public void ForAsset_NoAccounts_ThrowsAssetNotFound()
        {
            var strategy = CreateStrategy();

            Assert.ThrowsAsync<ImmichFrame.Core.Exceptions.AssetNotFoundException>(() =>
                strategy.ForAsset(Guid.NewGuid(), _ => Task.FromResult("ok")));
        }

        private TotalAccountImagesSelectionStrategy CreateStrategy(params IAccountImmichFrameLogic[] accounts)
            => new(NullLogger<TotalAccountImagesSelectionStrategy>.Instance, _mockTracker.Object, accounts.ToList());

        private static Mock<IAccountImmichFrameLogic> CreateAccount(long totalAssets, IEnumerable<AssetResponseDto> assets)
        {
            var mock = new Mock<IAccountImmichFrameLogic>();
            mock.Setup(a => a.GetTotalAssets()).ReturnsAsync(totalAssets);
            mock.Setup(a => a.GetAssets()).ReturnsAsync(assets);
            return mock;
        }

        private static AssetResponseDto CreateAsset() => new()
        {
            Id = Guid.NewGuid(),
            OriginalPath = "/path/asset.jpg",
            Type = AssetTypeEnum.IMAGE,
        };

        [Test]
        public async Task GetAssets_NoAccounts_ReturnsEmpty()
        {
            var strategy = CreateStrategy();

            var assets = await strategy.GetAssets();

            Assert.That(assets, Is.Empty);
        }

        [Test]
        public async Task GetAssets_AllAccountsEmpty_ReturnsEmptyWithoutNaN()
        {
            var account1 = CreateAccount(0, Enumerable.Empty<AssetResponseDto>());
            var account2 = CreateAccount(0, Enumerable.Empty<AssetResponseDto>());
            var strategy = CreateStrategy(account1.Object, account2.Object);

            var assets = await strategy.GetAssets();

            Assert.That(assets, Is.Empty);
        }

        [Test]
        public async Task GetAssets_UnevenAccounts_LargestAccountKeepsAllAssets()
        {
            var largeAssets = Enumerable.Range(0, 10).Select(_ => CreateAsset()).ToList();
            var smallAssets = Enumerable.Range(0, 10).Select(_ => CreateAsset()).ToList();
            var largeAccount = CreateAccount(1000, largeAssets);
            var smallAccount = CreateAccount(100, smallAssets);
            var strategy = CreateStrategy(largeAccount.Object, smallAccount.Object);

            var result = (await strategy.GetAssets()).ToList();

            var fromLarge = result.Count(t => ReferenceEquals(t.Item1, largeAccount.Object));
            var fromSmall = result.Count(t => ReferenceEquals(t.Item1, smallAccount.Object));
            Assert.Multiple(() =>
            {
                // The account with the most assets keeps its full batch, smaller ones are scaled.
                Assert.That(fromLarge, Is.EqualTo(10));
                Assert.That(fromSmall, Is.EqualTo(1));
            });
        }

        [Test]
        public async Task GetAssets_RecordsEveryReturnedAssetWithTracker()
        {
            var assets = Enumerable.Range(0, 5).Select(_ => CreateAsset()).ToList();
            var account = CreateAccount(5, assets);
            var strategy = CreateStrategy(account.Object);

            var result = (await strategy.GetAssets()).ToList();

            Assert.That(result, Has.Count.EqualTo(5));
            _mockTracker.Verify(
                t => t.RecordAssetLocation(account.Object, It.IsAny<Guid>()),
                Times.Exactly(5));
        }

        [Test]
        public async Task GetNextAsset_ReturnsAssetAndRecordsLocation()
        {
            var asset = CreateAsset();
            var account = CreateAccount(1, new[] { asset });
            account.Setup(a => a.GetNextAsset()).ReturnsAsync(asset);
            var strategy = CreateStrategy(account.Object);

            var result = await strategy.GetNextAsset();

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Value.Item2.Id, Is.EqualTo(asset.Id));
            _mockTracker.Verify(t => t.RecordAssetLocation(account.Object, asset.Id), Times.Once);
        }
    }
}
