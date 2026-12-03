using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Tests.Workforce;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The query of the Visits page, which moved from <c>VisitsController</c> into <see cref="VisitListQuery"/>. These pin
/// what the page listed before the move: every open visit by default, or the visits of a status; a search on the visit
/// number, work order number or summary; the visits of a day in the dispatch time zone; the visits of a technician; and
/// how many match, a page at a time.
/// </summary>
public sealed class VisitListQueryTests
{
    /// <summary>
    /// Each filter of the page lists the visits it listed before, with the count of all that match.
    /// </summary>
    [Fact]
    public async Task PageAsync_FiltersByStatusSearchDayAndTechnician()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (_, heat) = await kit.AddJobAsync("No heat", DispatchKit.South, workOrder => workOrder.Priority = WorkOrderPriority.High);
        var (_, fan) = await kit.AddJobAsync("Noisy fan", DispatchKit.Depot);
        var (_, leak) = await kit.AddJobAsync("Leaky pipe", DispatchKit.Depot);
        var assigned = await kit.AssignAsync(fan, DispatchKit.Monday(10), ana);

        Assert.True(assigned.Succeeded);

        // Act
        var open = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.OpenFilter });
        var all = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter });
        var unscheduled = await PageAsync(kit, new VisitListFilter { Status = nameof(VisitStatus.Unscheduled) });
        var bySummary = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter, Search = "  heat " });
        var byNumber = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter, Search = fan.Number });
        var onMonday = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter, Day = PlanningKit.Monday, TimeZoneId = PlanningKit.Zone });
        var onTuesday = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter, Day = PlanningKit.Monday.AddDays(1), TimeZoneId = PlanningKit.Zone });
        var anasVisits = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.AllFilter, WorkerId = ana.ItemId });
        var firstPage = await PageAsync(kit, new VisitListFilter { Status = VisitListQuery.OpenFilter }, take: 1);

        // Assert
        Assert.Equal(3, open.Count);
        Assert.Equal(heat.ItemId, open.Items[0].ItemId);
        Assert.Equal(Ids(heat, fan, leak), Ids(open.Items));
        Assert.Equal(3, all.Count);
        Assert.Equal(2, unscheduled.Count);
        Assert.Equal(Ids(heat, leak), Ids(unscheduled.Items));
        Assert.Equal([heat.ItemId], bySummary.Items.Select(visit => visit.ItemId));
        Assert.Equal([fan.ItemId], byNumber.Items.Select(visit => visit.ItemId));
        Assert.Equal([fan.ItemId], onMonday.Items.Select(visit => visit.ItemId));
        Assert.Empty(onTuesday.Items);
        Assert.Equal([fan.ItemId], anasVisits.Items.Select(visit => visit.ItemId));
        Assert.Equal(3, firstPage.Count);
        Assert.Equal([heat.ItemId], firstPage.Items.Select(visit => visit.ItemId));
    }

    // The ids of the visits, in a fixed order, to compare which visits a filter lists.
    private static string[] Ids(params IEnumerable<ServiceVisit> visits)
        => [.. visits.Select(visit => visit.ItemId).Order(StringComparer.Ordinal)];

    private static Task<(int Count, IReadOnlyList<ServiceVisit> Items)> PageAsync(DispatchKit kit, VisitListFilter filter, int take = 20)
        => kit.Harness.RunAsync(services => VisitListQuery.PageAsync(services.GetRequiredService<ISession>(), filter, 0, take), commit: false);
}
