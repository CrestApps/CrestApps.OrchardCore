using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.TaxBandits.ViewModels;

/// <summary>
/// The keys of one console on the settings page.
/// </summary>
public class TaxBanditsKeySetViewModel
{
    /// <summary>Gets or sets the client id.</summary>
    public string ClientId { get; set; }

    /// <summary>Gets or sets the client secret as posted.</summary>
    public SecretInputViewModel ClientSecret { get; set; }

    /// <summary>Gets or sets the user token as posted.</summary>
    public SecretInputViewModel UserToken { get; set; }

    /// <summary>Gets or sets whether the stored keys are removed.</summary>
    public bool Remove { get; set; }

    /// <summary>Gets or sets whether all the keys are stored.</summary>
    [BindNever]
    public bool IsConfigured { get; set; }
}
