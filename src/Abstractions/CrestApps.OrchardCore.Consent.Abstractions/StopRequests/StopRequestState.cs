namespace CrestApps.OrchardCore.Consent.StopRequests;

/// <summary>
/// What a person decided about a message that may be a request to stop.
/// </summary>
public enum StopRequestState
{
    /// <summary>
    /// Nobody read it yet. No machine contacts the address until somebody does.
    /// </summary>
    Open,

    /// <summary>
    /// It was a request to stop, which is recorded.
    /// </summary>
    Stop,

    /// <summary>
    /// It was something else.
    /// </summary>
    NotAStop,
}
