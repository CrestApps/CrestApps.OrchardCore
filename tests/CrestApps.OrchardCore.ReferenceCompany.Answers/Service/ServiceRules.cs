namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The company's rules for its service desk and its visits.
/// </summary>
/// <param name="Hours">The hours the targets of tickets are counted in.</param>
/// <param name="Policy">The service level policy.</param>
/// <param name="ReopenWindowDays">How many days after it was solved a reply opens a ticket again.</param>
public sealed record ServiceRules(ServiceHours Hours, ServicePolicy Policy, int ReopenWindowDays);
