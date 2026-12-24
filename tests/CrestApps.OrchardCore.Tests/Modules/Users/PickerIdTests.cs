using System.Reflection;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.BusinessHours.ViewComponents;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Resources.ViewComponents;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Staff.ViewComponents;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Teams.ViewComponents;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.ViewComponents;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The shared pickers take the id that a label's <c>asp-for</c> points to, and post under the field's own name.
/// </summary>
/// <remarks>
/// Each picker used to make up an id of its own, such as <c>user-picker-UserId</c>. The label above it pointed to an id
/// that was not on the page, so a click on it did nothing, and neither a screen reader nor the AI chat knew what the
/// picker was for. Scripts find a picker by this id too, so changing it again breaks them.
/// </remarks>
public sealed class PickerIdTests
{
    private static readonly Dictionary<string, Func<string, Task<IViewComponentResult>>> _pickers = new(StringComparer.Ordinal)
    {
        [nameof(UserPickerViewComponent)] = name => CreateUserPicker().InvokeAsync(name),
        [nameof(StaffPickerViewComponent)] = name => Attach(new StaffPickerViewComponent(Stub<IStaffDirectory>(directory =>
            directory.Setup(service => service.GetNamesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, string>())))).InvokeAsync(name),
        [nameof(TeamPickerViewComponent)] = name => Attach(new TeamPickerViewComponent(Stub<ITeamManager>(manager =>
            manager.Setup(service => service.ListTreeAsync(It.IsAny<CancellationToken>())).ReturnsAsync([])))).InvokeAsync(name),
        [nameof(PartyPickerViewComponent)] = name => Attach(new PartyPickerViewComponent(Stub<IPartyDirectory>(directory =>
            directory.Setup(service => service.GetNamesAsync(It.IsAny<IEnumerable<PartyRef>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<PartyRef, string>())))).InvokeAsync(name),
        [nameof(RecordPickerViewComponent)] = name => Attach(new RecordPickerViewComponent(Stub<IRecordDirectory>(directory =>
            directory.Setup(service => service.GetSource("Order")).Returns(CreateRecordSource())), new SourceTextLocalizerFactory())).InvokeAsync(name, "Order"),
        [nameof(HoursSchedulePickerViewComponent)] = name => Attach(new HoursSchedulePickerViewComponent(Stub<IOpenHoursService>(service =>
            service.Setup(hours => hours.ListSchedulesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([])))).InvokeAsync(name),
    };

    /// <summary>
    /// The pickers, each with a plain field, a field behind a display driver's prefix, and one in a repeated row.
    /// </summary>
    public static TheoryData<string, string, string, string> Fields()
    {
        var data = new TheoryData<string, string, string, string>();

        foreach (var picker in _pickers.Keys)
        {
            data.Add(picker, string.Empty, "UserId", "UserId");
            data.Add(picker, "StaffMember", "UserId", "StaffMember_UserId");
            data.Add(picker, "TicketMacro", "Steps[2].ApproverIds", "TicketMacro_Steps_2__ApproverIds");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public async Task APicker_HasTheIdItsLabelPointsTo_AndPostsTheField(string picker, string prefix, string field, string expectedId)
    {
        // Arrange
        var name = string.IsNullOrEmpty(prefix) ? field : $"{prefix}.{field}";

        // Act
        var result = Assert.IsType<ViewViewComponentResult>(await _pickers[picker](name));

        // Assert
        Assert.Equal(expectedId, Read(result, "Id"));
        Assert.Equal(name, Read(result, "InputName"));
        Assert.Equal(expectedId, LabelTarget(prefix, field));
    }

    [Fact]
    public void EverySharedPicker_IsCovered()
    {
        // Arrange: the date range picker is left out, because it has several fields and labels them itself.
        Assembly[] assemblies =
        [
            typeof(UserPickerViewComponent).Assembly,
            typeof(StaffPickerViewComponent).Assembly,
            typeof(TeamPickerViewComponent).Assembly,
            typeof(PartyPickerViewComponent).Assembly,
            typeof(HoursSchedulePickerViewComponent).Assembly,
        ];

        // Act
        var pickers = assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => typeof(ViewComponent).IsAssignableFrom(type) && type.Name.EndsWith("PickerViewComponent", StringComparison.Ordinal))
            .Where(type => type != typeof(DateRangePickerViewComponent))
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal);

        // Assert
        Assert.Equal(_pickers.Keys.Order(StringComparer.Ordinal), pickers);
    }

    [Fact]
    public void AnItemSelector_KeepsTheIdItIsGiven_AndTakesANameForARowWithoutALabel()
    {
        // Act
        var result = Assert.IsType<ViewViewComponentResult>(new ItemSelectorViewComponent().Invoke("grants-0", "Grants[0].CourseId", "/search", label: "Course"));

        // Assert
        var model = Assert.IsType<ItemSelectorViewModel>(result.ViewData.Model);
        Assert.Equal("grants-0", model.Id);
        Assert.Equal("Grants[0].CourseId", model.InputName);
        Assert.Equal("Course", model.Label);
    }

    private static object Read(ViewViewComponentResult result, string property)
    {
        var model = result.ViewData.Model;

        return model.GetType().GetProperty(property).GetValue(model);
    }

    /// <summary>
    /// What <c>&lt;label asp-for="..."&gt;</c> writes in its <c>for</c>, from the generator the tag helper uses.
    /// </summary>
    private static string LabelTarget(string prefix, string field)
    {
        using var services = new ServiceCollection().AddLogging().AddMvcCore().AddViews().Services.BuildServiceProvider();
        var metadata = services.GetRequiredService<IModelMetadataProvider>();
        var viewData = new ViewDataDictionary(metadata, new ModelStateDictionary());

        viewData.TemplateInfo.HtmlFieldPrefix = prefix;

        var viewContext = new ViewContext { HttpContext = new DefaultHttpContext { RequestServices = services }, ViewData = viewData };
        var explorer = metadata.GetModelExplorerForType(typeof(string), null);
        var label = services.GetRequiredService<IHtmlGenerator>().GenerateLabel(viewContext, explorer, field, "Label", null);

        return label.Attributes["for"];
    }

    private static UserPickerViewComponent CreateUserPicker()
    {
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        return Attach(new UserPickerViewComponent(userManager.Object, Mock.Of<IDisplayNameProvider>()));
    }

    private static IRecordSource CreateRecordSource()
    {
        var source = new Mock<IRecordSource>();

        source.SetupGet(record => record.Kind).Returns("Order");
        source.SetupGet(record => record.DisplayName).Returns(new LocalizationSource("Order"));

        return source.Object;
    }

    private static TService Stub<TService>(Action<Mock<TService>> setup)
        where TService : class
    {
        var service = new Mock<TService>();

        setup(service);

        return service.Object;
    }

    private static TComponent Attach<TComponent>(TComponent component)
        where TComponent : ViewComponent
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(Mock.Of<ICompositeViewEngine>()).BuildServiceProvider(),
        };

        component.ViewComponentContext = new ViewComponentContext
        {
            ViewContext = new ViewContext
            {
                HttpContext = httpContext,
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
            },
        };

        return component;
    }
}
