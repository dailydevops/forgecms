namespace NetEvolve.ForgeCMS.Diagnostics;

using System;

/// <summary>The life cycle of the link pass as one value, so a requested change is always either pending or being passed.</summary>
[Flags]
internal enum LinkCheckState
{
    Idle = 0,
    Requested = 1,
    Passing = 2,
}
