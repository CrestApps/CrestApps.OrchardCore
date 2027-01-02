namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The service level policy of every desk. Its targets are in <c>service-targets.csv</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="WarningPercent">How much of a target passes before a warning.</param>
public sealed record ServicePolicy(string Name, int WarningPercent);
