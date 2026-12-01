namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// What happened to a campaign's test e-mail.
/// </summary>
public sealed class CampaignTestResult
{
    private CampaignTestResult(CampaignTestStatus status, string error)
    {
        Status = status;
        Error = error;
    }

    /// <summary>
    /// Gets what happened to the test.
    /// </summary>
    public CampaignTestStatus Status { get; }

    /// <summary>
    /// Gets why the test was not sent, when it failed.
    /// </summary>
    public string Error { get; }

    /// <summary>
    /// Returns the result of a test the address's mail server accepted.
    /// </summary>
    public static CampaignTestResult Sent()
        => new(CampaignTestStatus.Sent, null);

    /// <summary>
    /// Returns the result of a test the address's sending limits held back, or that waits for a retry: the messaging
    /// outbox sends it later.
    /// </summary>
    public static CampaignTestResult Queued()
        => new(CampaignTestStatus.Queued, null);

    /// <summary>
    /// Returns the result of a test that was not sent.
    /// </summary>
    /// <param name="error">Why it was not sent.</param>
    public static CampaignTestResult Failed(string error)
        => new(CampaignTestStatus.Failed, error);
}

/// <summary>
/// What happened to a campaign's test e-mail.
/// </summary>
public enum CampaignTestStatus
{
    /// <summary>
    /// The address's mail server accepted it.
    /// </summary>
    Sent,

    /// <summary>
    /// It waits in the messaging outbox for the address's turn, or for a retry.
    /// </summary>
    Queued,

    /// <summary>
    /// It was not sent.
    /// </summary>
    Failed,
}
