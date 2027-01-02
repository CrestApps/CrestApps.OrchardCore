namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// TaxBandits refused the keys, so nothing was sent.
/// </summary>
public sealed class TaxBanditsSignInException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsSignInException"/> class.
    /// </summary>
    /// <param name="answer">What TaxBandits said, or <see langword="null"/>.</param>
    public TaxBanditsSignInException(string answer)
        : base("TaxBandits refused the keys.")
    {
        Answer = string.IsNullOrWhiteSpace(answer) ? "HTTP 401" : answer;
    }

    /// <summary>
    /// Gets what TaxBandits said, written for the owner of the account.
    /// </summary>
    public string Answer { get; }
}
