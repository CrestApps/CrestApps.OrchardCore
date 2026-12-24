using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// The Work Order Settings pages delete a type, checklist or sub-status through <see cref="WorkOrderSettingDeletion"/>.
/// These tests pin what the pages did before the code moved there: a type is kept while a work order is of it, a
/// checklist while a type names it, a sub-status is always deleted, a missing record or an unknown list is not found,
/// and a delete removes only the record asked for.
/// </summary>
public sealed class WorkOrderSettingDeletionTests : IAsyncLifetime
{
    private CalendarTestHarness _harness;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddWorkOrdersWithServiceLevels();
                services.AddScoped<WorkOrderSettingDeletion>();
            },
            WorkOrderTestStores.CreateSchemaAsync,
            WorkOrderTestStores.IndexProviders,
            WorkOrderTestStores.Collections);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    /// <summary>
    /// A type no work order is of is deleted, and the other types stay.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_ATypeNoWorkOrderUses_IsDeleted_AndOnlyIt()
    {
        // Arrange
        var unused = await CreateAsync<WorkOrderType>(type => type.Name = "Inspection");
        var other = await CreateAsync<WorkOrderType>(type => type.Name = "Repair");

        // Act
        var result = await DeleteAsync(WorkOrderSettingKinds.Types, unused);

        // Assert
        Assert.Equal(new WorkOrderSettingDeleteResult(WorkOrderSettingDeleteOutcome.Deleted, "Inspection"), result);
        Assert.Equal([other], await IdsAsync<WorkOrderType>());
    }

    /// <summary>
    /// A type a work order is of is kept, and named.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_ATypeAWorkOrderUses_IsKept()
    {
        // Arrange
        var used = await CreateAsync<WorkOrderType>(type => type.Name = "Repair");
        await _harness.RunAsync(services => services.GetRequiredService<WorkOrderStore>().CreateAsync(new WorkOrder { ItemId = "wo-1", Number = "WO-00001", TypeId = used, Summary = "No heat" }).AsTask());

        // Act
        var result = await DeleteAsync(WorkOrderSettingKinds.Types, used);

        // Assert
        Assert.Equal(new WorkOrderSettingDeleteResult(WorkOrderSettingDeleteOutcome.InUse, "Repair"), result);
        Assert.Equal([used], await IdsAsync<WorkOrderType>());
    }

    /// <summary>
    /// A checklist a type names is kept; one no type names is deleted, and only it.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_AChecklist_IsKeptWhileATypeNamesIt()
    {
        // Arrange
        var named = await CreateAsync<ChecklistTemplate>(checklist => checklist.Name = "Safety check");
        var unnamed = await CreateAsync<ChecklistTemplate>(checklist => checklist.Name = "Handover");
        await CreateAsync<WorkOrderType>(type =>
        {
            type.Name = "Repair";
            type.ChecklistTemplateIds = [named];
        });

        // Act
        var kept = await DeleteAsync(WorkOrderSettingKinds.Checklists, named);
        var deleted = await DeleteAsync(WorkOrderSettingKinds.Checklists, unnamed);

        // Assert
        Assert.Equal(new WorkOrderSettingDeleteResult(WorkOrderSettingDeleteOutcome.InUse, "Safety check"), kept);
        Assert.Equal(new WorkOrderSettingDeleteResult(WorkOrderSettingDeleteOutcome.Deleted, "Handover"), deleted);
        Assert.Equal([named], await IdsAsync<ChecklistTemplate>());
    }

    /// <summary>
    /// A sub-status is deleted whatever uses it, and only it.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_ASubStatus_IsDeleted()
    {
        // Arrange
        var waiting = await CreateAsync<WorkOrderSubStatus>(subStatus => subStatus.Name = "Waiting for parts");
        var travelling = await CreateAsync<WorkOrderSubStatus>(subStatus => subStatus.Name = "Travelling");

        // Act
        var result = await DeleteAsync(WorkOrderSettingKinds.SubStatuses, waiting);

        // Assert
        Assert.Equal(new WorkOrderSettingDeleteResult(WorkOrderSettingDeleteOutcome.Deleted, "Waiting for parts"), result);
        Assert.Equal([travelling], await IdsAsync<WorkOrderSubStatus>());
    }

    /// <summary>
    /// A record that does not exist, or no id, is not found in each list.
    /// </summary>
    [Theory]
    [InlineData(WorkOrderSettingKinds.Types, "missing")]
    [InlineData(WorkOrderSettingKinds.Checklists, "missing")]
    [InlineData(WorkOrderSettingKinds.SubStatuses, "missing")]
    [InlineData(WorkOrderSettingKinds.Types, null)]
    [InlineData(WorkOrderSettingKinds.SubStatuses, "")]
    public async Task DeleteAsync_AMissingRecord_IsNotFound(string kind, string id)
    {
        // Act
        var result = await DeleteAsync(kind, id);

        // Assert
        Assert.Equal(WorkOrderSettingDeleteOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// A list the pages don't delete from, such as service levels, gives no result, so the page answers not found.
    /// </summary>
    [Theory]
    [InlineData("unknown", "id-1")]
    [InlineData(WorkOrderSettingKinds.ServiceLevels, "id-1")]
    [InlineData("unknown", null)]
    public async Task DeleteAsync_AnUnknownList_GivesNoResult(string kind, string id)
    {
        // Act
        var result = await DeleteAsync(kind, id);

        // Assert
        Assert.Null(result);
    }

    private Task<WorkOrderSettingDeleteResult> DeleteAsync(string kind, string id)
        => _harness.RunAsync(services => services.GetRequiredService<WorkOrderSettingDeletion>().DeleteAsync(kind, id, TestContext.Current.CancellationToken));

    private Task<string> CreateAsync<T>(Action<T> configure)
        where T : CrestApps.Core.Models.CatalogItem, new()
        => _harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<WorkOrderSettingManager<T>>();
            var item = await manager.NewAsync();

            configure(item);
            await manager.CreateAsync(item);

            return item.ItemId;
        });

    private Task<string[]> IdsAsync<T>()
        where T : CrestApps.Core.Models.CatalogItem, new()
        => _harness.RunAsync(async services => (await services.GetRequiredService<WorkOrderSettingManager<T>>().GetAllAsync()).Select(item => item.ItemId).ToArray(), commit: false);
}
