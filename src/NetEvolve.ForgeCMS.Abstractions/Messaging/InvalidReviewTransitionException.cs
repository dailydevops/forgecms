namespace NetEvolve.ForgeCMS.Abstractions.Messaging;

/// <summary>
/// Thrown when a review command does not fit the state of the item or the review step: approve or reject of an item
/// that is not in review, submit of an item that is already in review or not a draft, withdraw of an item that is not
/// in review, and submit or withdraw while the review step is switched off. The message is fixed and carries no request data.
/// </summary>
public sealed class InvalidReviewTransitionException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="InvalidReviewTransitionException"/> class.</summary>
    public InvalidReviewTransitionException()
        : base("The review command is not valid for the current state of the content.") { }

    /// <summary>Initializes a new instance of the <see cref="InvalidReviewTransitionException"/> class.</summary>
    /// <param name="message">The message.</param>
    public InvalidReviewTransitionException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="InvalidReviewTransitionException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public InvalidReviewTransitionException(string message, Exception innerException)
        : base(message, innerException) { }
}
