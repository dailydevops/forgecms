namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Why an import request was refused.</summary>
public enum ImportRejectionReason
{
    /// <summary>No importer has the given identifier.</summary>
    UnknownImporter,

    /// <summary>The file name extension is not one the importer accepts.</summary>
    ExtensionNotAllowed,

    /// <summary>An option key or value is not valid.</summary>
    InvalidOptions,
}
