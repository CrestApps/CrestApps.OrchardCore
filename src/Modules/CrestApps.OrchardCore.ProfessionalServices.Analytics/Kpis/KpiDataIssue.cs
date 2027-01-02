namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>Records the KPIs leave out: of a data set, for <see cref="KpiDataIssueKind.NoExchangeRate"/> how many
/// amounts of which currency, and for <see cref="KpiDataIssueKind.NoProfitability"/> how many agreements.</summary>
public sealed record KpiDataIssue(string Source, string DataSet, KpiDataIssueKind Kind, string Currency = null, int Count = 0);
