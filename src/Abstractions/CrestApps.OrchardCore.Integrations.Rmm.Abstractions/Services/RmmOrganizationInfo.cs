namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// An organization (client) of an RMM tool.
/// </summary>
/// <param name="ExternalId">Its id in the tool.</param>
/// <param name="Name">Its name.</param>
public sealed record RmmOrganizationInfo(string ExternalId, string Name);
