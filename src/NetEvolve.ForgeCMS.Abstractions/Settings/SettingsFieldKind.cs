namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>The kind of input an editor shows for a settings field.</summary>
public enum SettingsFieldKind
{
    /// <summary>Free text, also used for enumerations.</summary>
    Text = 0,

    /// <summary>A number.</summary>
    Number = 1,

    /// <summary>A yes or no value; its text is <see langword="true"/> or <see langword="false"/>.</summary>
    Boolean = 2,
}
