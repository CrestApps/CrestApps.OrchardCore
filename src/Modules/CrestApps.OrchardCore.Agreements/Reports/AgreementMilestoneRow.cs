using CrestApps.OrchardCore.Agreements.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// A milestone of an agreement.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Milestone">The milestone.</param>
public sealed record AgreementMilestoneRow(Agreement Agreement, AgreementMilestone Milestone);
