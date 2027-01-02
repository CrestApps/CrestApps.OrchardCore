using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// The editor of an RMM connection.
/// </summary>
public class RmmConnectionViewModel
{
    public string Name { get; set; }

    public string Provider { get; set; }

    public string DataConnectionId { get; set; }

    public bool Enabled { get; set; }

    public string DeskId { get; set; }

    public string TriageDeskId { get; set; }

    public bool AutoResolve { get; set; }

    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the webhook key, typed or picked from the site's secrets, kept with the data connection. Left empty it
    /// keeps the saved one.
    /// </summary>
    public SecretInputViewModel WebhookKey { get; set; }

    /// <summary>Gets or sets whether to remove the saved webhook key.</summary>
    public bool RemoveWebhookKey { get; set; }

    /// <summary>Gets or sets whether the data connection already holds a webhook key.</summary>
    [BindNever]
    public bool HasWebhookKey { get; set; }

    [BindNever]
    public string WebhookUrl { get; set; }

    [BindNever]
    public string SignatureHeader { get; set; }

    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> DataConnections { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Desks { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> AssetTypes { get; set; } = [];
}
