using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.MailingLists.ViewModels;

/// <summary>
/// The editor of the proof of consent settings.
/// </summary>
public class MailingListConsentSettingsViewModel
{
    /// <summary>
    /// Gets or sets how the addresses of the sign-up and confirming requests are kept.
    /// </summary>
    public RemoteAddressStorageMode RemoteAddressMode { get; set; }
}
