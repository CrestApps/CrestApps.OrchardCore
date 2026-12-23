using CrestApps.Core.Azure.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AzureAIInference.ViewModels;

/// <summary>
/// Represents the view model for azure AI inference connection.
/// </summary>
public class AzureAIInferenceConnectionViewModel
{
    /// <summary>
    /// Gets or sets the endpoint.
    /// </summary>
    public string Endpoint { get; set; }

    /// <summary>
    /// Gets or sets the authentication type.
    /// </summary>
    public AzureAuthenticationType AuthenticationType { get; set; }

    /// <summary>
    /// Gets or sets the api key.
    /// </summary>
    public SecretInputViewModel ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the identity id.
    /// </summary>
    public string IdentityId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has api key.
    /// </summary>
    [BindNever]
    public bool HasApiKey { get; set; }

    /// <summary>
    /// Gets or sets the authentication types.
    /// </summary>
    [BindNever]
    public IEnumerable<SelectListItem> AuthenticationTypes { get; set; }
}
