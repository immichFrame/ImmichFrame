using ImmichFrame.Core.Interfaces;

namespace ImmichFrame.Core.Logic.AccountSelection;

public interface IAssetAccountTracker
{
    ValueTask<bool> RecordAssetLocation(IAccountImmichFrameLogic account, Guid assetId);

    /// <summary>
    /// The accounts that may have served this asset. A Bloom filter can report an account that
    /// never did, so callers must be ready for the first one to be wrong.
    /// </summary>
    IReadOnlyList<IAccountImmichFrameLogic> AccountsFor(Guid assetId);
}