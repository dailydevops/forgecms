namespace NetEvolve.ForgeCMS.Admin.Content;

/// <summary>Tracks open modal dialogs so the layout can make the rest of the page inert.</summary>
public sealed class ModalState
{
    private int _open;

    /// <summary>Raised when <see cref="IsOpen"/> may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets a value indicating whether at least one modal dialog is open.</summary>
    public bool IsOpen => _open > 0;

    internal void Opened()
    {
        _open++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void Closed()
    {
        _open--;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
