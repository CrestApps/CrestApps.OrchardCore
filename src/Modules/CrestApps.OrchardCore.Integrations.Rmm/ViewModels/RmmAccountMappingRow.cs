using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// A row of the account mapping list.
/// </summary>
/// <param name="Mapping">The mapping.</param>
/// <param name="ConnectionName">Its connection's name.</param>
/// <param name="AccountName">Its account's name.</param>
public sealed record RmmAccountMappingRow(RmmAccountMapping Mapping, string ConnectionName, string AccountName);
