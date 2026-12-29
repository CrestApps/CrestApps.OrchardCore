using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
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

/// <summary>
/// The editor of an account mapping.
/// </summary>
public class RmmAccountMappingViewModel
{
    public string ConnectionId { get; set; }

    public string ExternalOrganizationId { get; set; }

    public string ExternalOrganizationName { get; set; }

    public string AccountId { get; set; }

    public string DeskId { get; set; }

    [BindNever]
    public string AccountName { get; set; }

    [BindNever]
    public IList<SelectListItem> Connections { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Organizations { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Desks { get; set; } = [];
}

/// <summary>
/// A row of the account mapping list.
/// </summary>
/// <param name="Mapping">The mapping.</param>
/// <param name="ConnectionName">Its connection's name.</param>
/// <param name="AccountName">Its account's name.</param>
public sealed record RmmAccountMappingRow(RmmAccountMapping Mapping, string ConnectionName, string AccountName);

/// <summary>
/// A row of the alert list.
/// </summary>
/// <param name="Alert">The alert.</param>
/// <param name="ConnectionName">Its connection's name.</param>
/// <param name="AccountName">Its account's name.</param>
public sealed record RmmAlertRow(RmmAlert Alert, string ConnectionName, string AccountName);

/// <summary>
/// The filters of the alert list.
/// </summary>
public class RmmAlertListOptions
{
    /// <summary>
    /// Gets or sets words of the alert's title, its device's name, its key or its severity.
    /// </summary>
    public string Search { get; set; }

    public string ConnectionId { get; set; }

    public RmmAlertStatus? Status { get; set; }

    [BindNever]
    public List<SelectListItem> Connections { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];
}

/// <summary>
/// The alert list.
/// </summary>
public class RmmAlertListViewModel
{
    public RmmAlertListOptions Options { get; set; } = new();

    public AdminListContext<RmmAlert> List { get; set; }
}
