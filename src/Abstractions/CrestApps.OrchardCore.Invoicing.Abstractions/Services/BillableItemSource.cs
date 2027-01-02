using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A kind of billable item a module makes, such as approved time or rebillable expenses, by its
/// <see cref="Models.BillableItem.SourceType"/>: billing review names it in its source filter and a posting rule can
/// trust it.
/// </summary>
/// <param name="DisplayName">The name people see, such as "Time".</param>
/// <param name="Description">What the posting rule editor says about it, such as "approved time posted by time
/// approval"; <see langword="null"/> uses the name.</param>
public sealed record BillableItemSource(
    [property: JsonIgnore] LocalizationSource DisplayName,
    [property: JsonIgnore] LocalizationSource Description = null);
