using ImmichFrame.Core.Api;
using ImmichFrame.Core.Helpers;
using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Logic.Pool;

/// <summary>
/// Wraps an <see cref="IAssetPool"/> and deals assets from a shuffled deck: every asset
/// in the source is shown once before any photo repeats. When the deck empties, a new
/// shuffled deck is built from a fresh draw of the source, so newly added assets appear
/// on the next cycle without a restart.
///
/// Default mode is <see cref="ShuffleMode.Random"/> (unchanged behaviour). Opt into
/// exhaustive shuffle by setting <see cref="IAccountSettings.ShuffleMode"/> to
/// <see cref="ShuffleMode.Exhaustive"/>.
/// </summary>
public class ShuffleDeckPool(IAssetPool source) : AggregatingAssetPool
{
    /// <summary>Maximum assets loaded per deck cycle — matches Immich's random-search page limit.</summary>
    private const int MaxDeckSize = 1000;

    private readonly object _lock = new();
    private readonly Queue<AssetResponseDto> _deck = new();

    public override async Task<long> GetAssetCount(CancellationToken ct = default)
        => await source.GetAssetCount(ct);

    protected override async Task<AssetResponseDto?> GetNextAsset(CancellationToken ct)
    {
        // Fast path: deal from the existing deck without async I/O
        lock (_lock)
        {
            if (_deck.Count > 0)
                return _deck.Dequeue();
        }

        // Deck is empty — refill from the source
        await RefillDeck(ct);

        lock (_lock)
        {
            return _deck.Count > 0 ? _deck.Dequeue() : null;
        }
    }

    private async Task RefillDeck(CancellationToken ct)
    {
        var count = await source.GetAssetCount(ct);
        if (count == 0)
            return;

        var batchSize = (int)Math.Min(count, MaxDeckSize);
        var assets = (await source.GetAssets(batchSize, ct)).Shuffle().ToList();

        lock (_lock)
        {
            // Only refill if the deck is still empty — another thread may have
            // refilled it while we were loading.
            if (_deck.Count == 0)
            {
                foreach (var asset in assets)
                    _deck.Enqueue(asset);
            }
        }
    }
}
