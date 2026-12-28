using CrestApps.OrchardCore.Psa.Analytics.Kpis;

namespace CrestApps.OrchardCore.Psa.Analytics.Services;

/// <summary>
/// What <see cref="PsaKpiDataLoader"/> loads beside the records every KPI needs. Each is computed by its block per
/// agreement or project, so only what shows it asks for it.
/// </summary>
/// <param name="Profitability">The period to load the profitability of agreements for; <see langword="null"/> for none.</param>
/// <param name="Projects">Whether to load the projects with their budget, actual cost and forecast.</param>
public sealed record KpiLoadOptions(KpiPeriod? Profitability = null, bool Projects = false);
