namespace NetEvolve.ForgeCMS.Admin.Authorization;

/// <summary>
/// Whether the sign-in of one circuit was revoked by the revalidation. Scoped, so a circuit has its own flag. Once set it never goes back: the user
/// has to load the admin again. The actor service and the role authorizer check it first.
/// </summary>
internal sealed class AdminSessionState
{
    private volatile bool _revoked;

    public bool IsRevoked => _revoked;

    /// <summary>Raised once, from the thread that revoked the session.</summary>
    public event EventHandler? Changed;

    public void Revoke()
    {
        if (_revoked)
        {
            return;
        }

        _revoked = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
