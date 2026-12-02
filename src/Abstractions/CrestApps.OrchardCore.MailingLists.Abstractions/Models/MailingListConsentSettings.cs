using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.MailingLists.Models;

/// <summary>
/// The site's settings of the proof of consent mailing lists keep (<b>Settings</b> → <b>Mailing Lists</b>).
/// </summary>
public sealed class MailingListConsentSettings
{
    /// <summary>
    /// Gets or sets how the addresses of the sign-up and confirming requests are kept. Hashed by default.
    /// </summary>
    public RemoteAddressStorageMode RemoteAddressMode { get; set; } = RemoteAddressStorageMode.Hashed;
}
