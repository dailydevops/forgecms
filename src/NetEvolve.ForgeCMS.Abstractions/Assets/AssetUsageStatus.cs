namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>How far an <see cref="AssetUsageResult"/> can be trusted.</summary>
public enum AssetUsageStatus
{
    /// <summary>The answer reflects the last finished evaluation and no change is waiting to be evaluated.</summary>
    Current = 0,

    /// <summary>A change is not evaluated yet (or an evaluation is running); the answer may miss or still list users.</summary>
    Stale = 1,

    /// <summary>A bound of the evaluation was reached or a page could not be evaluated; users may be missing.</summary>
    Incomplete = 2,

    /// <summary>No evaluation has finished since the start; nothing is known.</summary>
    NotReady = 3,
}
