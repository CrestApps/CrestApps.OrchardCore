using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// An allocation in the list, with what its row shows.
/// </summary>
/// <param name="Allocation">The allocation.</param>
/// <param name="PersonName">The person's name, or <see langword="null"/> for a work role.</param>
/// <param name="RoleName">The work role's name, or <see langword="null"/>.</param>
/// <param name="WorkItem">The work as the viewer may see it, or <see langword="null"/>.</param>
public sealed record AllocationRowViewModel(Allocation Allocation, string PersonName, string RoleName, WorkItemSummary WorkItem);
