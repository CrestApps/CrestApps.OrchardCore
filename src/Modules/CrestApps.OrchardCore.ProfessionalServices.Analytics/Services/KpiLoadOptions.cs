using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

/// <summary>
/// What <see cref="ProfessionalServicesKpiDataLoader"/> loads beside the records every KPI needs. Each is computed by its block per
/// agreement or project, so only what shows it asks for it.
/// </summary>
/// <param name="Profitability">The period to load the profitability of agreements for; <see langword="null"/> for none.</param>
/// <param name="Projects">Whether to load the projects with their budget, actual cost and forecast.</param>
public sealed record KpiLoadOptions(KpiPeriod? Profitability = null, bool Projects = false);
