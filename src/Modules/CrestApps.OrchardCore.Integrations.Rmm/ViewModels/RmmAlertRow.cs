using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// A row of the alert list.
/// </summary>
/// <param name="Alert">The alert.</param>
/// <param name="ConnectionName">Its connection's name.</param>
/// <param name="AccountName">Its account's name.</param>
public sealed record RmmAlertRow(RmmAlert Alert, string ConnectionName, string AccountName);
