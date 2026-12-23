namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The answer to a change of an authorization.
/// </summary>
public sealed class PaymentAuthorizationResult
{
    private readonly List<string> _errors = [];

    /// <summary>
    /// Gets or sets the authorization, or <see langword="null"/> when it was not found or not made.
    /// </summary>
    public PaymentAuthorization Authorization { get; set; }

    /// <summary>
    /// Gets or sets the signing link of a new request. Never keep or log it.
    /// </summary>
    public string SignUrl { get; set; }

    /// <summary>
    /// Gets or sets whether the signing link was e-mailed.
    /// </summary>
    public bool EmailSent { get; set; }

    /// <summary>
    /// Gets or sets whether the call changed the authorization. A call that finds the work done already succeeds without
    /// a change.
    /// </summary>
    public bool Changed { get; set; }

    /// <summary>
    /// Gets what went wrong, for the user.
    /// </summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>
    /// Gets a value indicating whether nothing went wrong.
    /// </summary>
    public bool Succeeded => _errors.Count == 0;

    /// <summary>
    /// Adds an error.
    /// </summary>
    /// <param name="error">The error, for the user.</param>
    /// <returns>This result.</returns>
    public PaymentAuthorizationResult Fail(string error)
    {
        _errors.Add(error);

        return this;
    }
}
