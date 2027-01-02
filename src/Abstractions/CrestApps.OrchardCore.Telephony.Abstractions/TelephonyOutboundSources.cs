namespace CrestApps.OrchardCore.Telephony;

/// <summary>
/// The ways Telephony calls people, as the outbound rules know them.
/// </summary>
public static class TelephonyOutboundSources
{
    /// <summary>
    /// A number dialed on the soft phone, from a recent call or from a link on a page.
    /// </summary>
    public const string SoftPhone = "telephony.soft-phone";

    /// <summary>
    /// A call handed on from the soft phone to another number.
    /// </summary>
    public const string SoftPhoneTransfer = "telephony.soft-phone-transfer";

    /// <summary>
    /// The soft phone's audio test, which calls the echo number of the settings.
    /// </summary>
    public const string AudioTest = "telephony.audio-test";
}
