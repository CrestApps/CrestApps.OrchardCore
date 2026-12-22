using CrestApps.Core.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Signatures.ViewModels;

/// <summary>
/// The <b>Settings</b> → <b>Signatures</b> editor.
/// </summary>
public class SignatureSettingsViewModel
{
    /// <summary>
    /// Gets or sets how the evidence keeps network addresses.
    /// </summary>
    public RemoteAddressStorageMode RemoteAddressMode { get; set; }

    /// <summary>
    /// Gets or sets the consent text, or empty for the built-in one.
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of the consent text.
    /// </summary>
    [BindNever]
    public int ConsentTextVersion { get; set; }

    /// <summary>
    /// Gets or sets the built-in consent text, shown as the placeholder.
    /// </summary>
    [BindNever]
    public string DefaultConsentText { get; set; }

    /// <summary>
    /// Gets or sets how many days a signing link works.
    /// </summary>
    public int LinkLifetimeDays { get; set; }
}
