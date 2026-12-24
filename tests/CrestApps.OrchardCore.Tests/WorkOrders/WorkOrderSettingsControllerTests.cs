using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Controllers;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using CrestApps.OrchardCore.WorkOrders.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// The Work Order Settings editors save a type, checklist or sub-status only when the form is valid: a fixed price
/// without a price, a field that did not bind or an editor card that refuses the post shows the form again and saves
/// nothing; and only someone who manages the settings deletes a record. These tests pin the order the editors check and
/// save in, as it was before their rules moved to <see cref="WorkOrderSettingsEditorRules"/>.
/// </summary>
public sealed class WorkOrderSettingsControllerTests
{
    private readonly InMemoryCatalog<WorkOrderType> _types = new();
    private readonly InMemoryCatalog<ChecklistTemplate> _checklists = new();
    private readonly InMemoryCatalog<WorkOrderSubStatus> _subStatuses = new();
    private readonly Mock<IDisplayManager<WorkOrderTypeEditViewModel>> _typeEditor = new();
    private readonly RecordingNotifier _notifier = new();

    /// <summary>
    /// A new type billed at a fixed price without a price is shown again with the error, and not added.
    /// </summary>
    [Fact]
    public async Task EditTypePost_AFixedPriceWithoutAPrice_ShowsTheFormAgain_AndAddsNoType()
    {
        // Arrange
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);

        // Act
        var result = await controller.EditTypePost(new WorkOrderTypeEditViewModel { Name = "Boiler service", BillingMode = WorkOrderBillingMode.FixedPrice });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(WorkOrderTypeEditViewModel.FixedPrice)));
        Assert.Empty(_types.Entries);
    }

    /// <summary>
    /// A type whose editor card, added by another module, refuses the post is shown again, and is not saved.
    /// </summary>
    [Fact]
    public async Task EditTypePost_WhenAnEditorCardRefuses_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        _types.Entries.Add(new WorkOrderType { ItemId = "type-1", Name = "Repair" });
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);
        _typeEditor
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<WorkOrderTypeEditViewModel>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => controller.ModelState.AddModelError("Pricing.Note", RefusingSectionDisplayDriver<WorkOrderTypeEditViewModel>.Error))
            .ReturnsAsync(Mock.Of<IShape>());

        // Act
        var result = await controller.EditTypePost(new WorkOrderTypeEditViewModel { Id = "type-1", Name = "Emergency repair" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey("Pricing.Note"));
        Assert.Equal(0, _types.UpdateCount);
    }

    /// <summary>
    /// A valid new type is added once.
    /// </summary>
    [Fact]
    public async Task EditTypePost_WhenTheFormIsValid_AddsTheTypeOnce()
    {
        // Arrange
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);

        // Act
        var result = await controller.EditTypePost(new WorkOrderTypeEditViewModel { Name = "Boiler service", BillingMode = WorkOrderBillingMode.FixedPrice, FixedPrice = 150m });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Boiler service", Assert.Single(_types.Entries).Name);
    }

    /// <summary>
    /// A checklist whose form had a field that did not bind is shown again, and is not saved.
    /// </summary>
    [Fact]
    public async Task EditChecklistPost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        _checklists.Entries.Add(new ChecklistTemplate { ItemId = "checklist-1", Name = "Safety check" });
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);
        controller.ModelState.AddModelError("Questions[0].Min", "The value 'low' is not valid.");

        // Act
        var result = await controller.EditChecklistPost(new ChecklistTemplateEditViewModel { Id = "checklist-1", Name = "Handover" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.Equal(0, _checklists.UpdateCount);
    }

    /// <summary>
    /// A sub-status whose form had a field that did not bind is shown again, and is not saved.
    /// </summary>
    [Fact]
    public async Task EditSubStatusPost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndSavesNothing()
    {
        // Arrange
        _subStatuses.Entries.Add(new WorkOrderSubStatus { ItemId = "sub-1", Name = "Waiting for parts" });
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);
        controller.ModelState.AddModelError(nameof(WorkOrderSubStatusEditViewModel.ParentStatus), "The value 'Paused' is not valid.");

        // Act
        var result = await controller.EditSubStatusPost(new WorkOrderSubStatusEditViewModel { Id = "sub-1", Name = "Travelling" });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.Equal(0, _subStatuses.UpdateCount);
    }

    /// <summary>
    /// Someone without the settings permission can't delete a record.
    /// </summary>
    [Fact]
    public async Task Delete_WithoutManageWorkOrderSettings_IsForbidden_AndDeletesNothing()
    {
        // Arrange
        _subStatuses.Entries.Add(new WorkOrderSubStatus { ItemId = "sub-1", Name = "Waiting for parts" });
        var controller = CreateController();

        // Act
        var result = await controller.Delete(WorkOrderSettingsController.SubStatuses, "sub-1");

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.Single(_subStatuses.Entries);
    }

    /// <summary>
    /// Someone who manages the settings deletes a record nothing uses, once.
    /// </summary>
    [Fact]
    public async Task Delete_WithManageWorkOrderSettings_DeletesTheRecord()
    {
        // Arrange
        _subStatuses.Entries.Add(new WorkOrderSubStatus { ItemId = "sub-1", Name = "Waiting for parts" });
        var controller = CreateController(WorkOrdersPermissions.ManageWorkOrderSettings);

        // Act
        var result = await controller.Delete(WorkOrderSettingsController.SubStatuses, "sub-1");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Empty(_subStatuses.Entries);
    }

    private static WorkOrderSettingManager<T> Manager<T>(InMemoryCatalog<T> catalog)
        where T : CatalogItem, new()
        => new(catalog, [], NullLogger<CatalogManager<T>>.Instance);

    private WorkOrderSettingsController CreateController(params Permission[] grants)
    {
        var types = Manager(_types);
        var checklists = Manager(_checklists);
        var subStatuses = Manager(_subStatuses);

        var policies = new Mock<IServiceLevelPolicyManager>();
        policies.Setup(manager => manager.ListByScopeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        // The delete action reads the deletion service from the request, over the same records.
        var services = new ServiceCollection()
            .AddSingleton(new WorkOrderSettingDeletion(types, checklists, policies.Object, [], subStatuses, Mock.Of<YesSqlSession>()))
            .BuildServiceProvider();

        // The work order store, which only the lists read, is passed as null.
        return new WorkOrderSettingsController(
            TestSecurity.Granting(grants),
            types,
            checklists,
            policies.Object,
            subStatuses,
            new WorkOrderLookups([]),
            workOrderStore: null,
            _notifier,
            _typeEditor.Object,
            Mock.Of<IDisplayManager<ChecklistTemplateEditViewModel>>(),
            Mock.Of<IDisplayManager<WorkOrderSubStatusEditViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            new EchoHtmlLocalizer<WorkOrderSettingsController>(),
            new PassThroughStringLocalizer<WorkOrderSettingsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin"), RequestServices = services } },
            TempData = Mock.Of<ITempDataDictionary>(),
            Url = Mock.Of<IUrlHelper>(),
        };
    }
}
