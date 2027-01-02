namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// What a contact is for.
/// </summary>
public enum ContactReason
{
    /// <summary>To sell something.</summary>
    Selling,

    /// <summary>To tell something nobody has to pay for.</summary>
    Telling,

    /// <summary>To say something about a deal that was made.</summary>
    AboutADeal,

    /// <summary>To call back somebody who asked for it.</summary>
    AskedToCallBack,

    /// <summary>To answer what somebody just wrote.</summary>
    Answering,

    /// <summary>To send a code somebody waits for.</summary>
    SendingACode,
}
