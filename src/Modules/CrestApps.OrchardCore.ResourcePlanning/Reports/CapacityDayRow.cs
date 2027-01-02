using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ResourcePlanning.Reports;

/// <summary>
/// A row of the capacity data set: one person on one of their dates.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Cell">The date.</param>
public sealed record CapacityDayRow(PersonCapacity Person, CapacityCell Cell);
