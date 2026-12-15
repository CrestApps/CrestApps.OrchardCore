using OrchardCore.ContentManagement.Handlers;
using System.Globalization;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.AI;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Bookings.AI;

/// <summary>
/// <c>setProductBooking</c> runs the booking editor's rules and needs the content editor's permission on the product,
/// <c>findBookingAvailability</c> and <c>addBookingToCart</c> work for any shopper as the storefront does and change only
/// the caller's own cart, and <c>syncBookingCalendar</c> needs Manage bookings and the Calendars feature. The content
/// tools leave the Booking part to <c>setProductBooking</c>.
/// </summary>
public sealed class BookingSetupAndShopperAIToolTests
{
    private static readonly DateTime _now = new(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IContentManager> _contentManager = new();
    private readonly Mock<IContentDefinitionManager> _definitions = new();
    private readonly Mock<ICartService> _carts = new();
    private readonly Mock<IBookingSlotStore> _slotStore = new();
    private readonly Mock<IBookingStore> _bookings = new();
    private readonly ContentItem _product;
    private IReadOnlyDictionary<string, string> _postedDetails;

    public BookingSetupAndShopperAIToolTests()
    {
        _product = new ContentItem { ContentItemId = "tour", ContentItemVersionId = "tour-1", ContentType = "Tour", DisplayText = "Coastal hike" };
        _product.Alter<BookingPart>(part =>
        {
            part.Kind = BookingKind.Departure;
            part.Capacity = 8;
        });

        var definition = new ContentTypeDefinition(
            "Tour",
            "Tour",
            [new ContentTypePartDefinition(nameof(BookingPart), new ContentPartDefinition(nameof(BookingPart), [], []), [])],
            []);

        foreach (var part in definition.Parts)
        {
            part.ContentTypeDefinition = definition;
        }

        _definitions.Setup(manager => manager.GetTypeDefinitionAsync("Tour")).ReturnsAsync(definition);
        _definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([]);
        _contentManager.Setup(manager => manager.GetAsync("tour", It.IsAny<VersionOptions>())).ReturnsAsync(_product);
        _contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        _carts.Setup(service => service.AddAsync("tour", null, null, It.IsAny<int>(), null, It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback((string _, string _, string _, int _, IReadOnlyDictionary<string, string> _, IReadOnlyDictionary<string, string> details, CancellationToken _) => _postedDetails = details)
            .ReturnsAsync(() => CartResult.Success(new Cart { Lines = [new CartLine { ContentItemId = "tour", Quantity = 2 }] }, new LocalizedString("added", "Coastal hike was added to your cart.")));
    }

    [Fact]
    public void BookingsStartup_RegistersTheNewToolsWithoutApproval_AndGuardsTheBookingPart()
    {
        // Act
        var (tools, guards) = Register(typeof(CrestApps.OrchardCore.Bookings.AIToolsStartup));
        var (calendarTools, _) = Register(typeof(BookingCalendarAIToolsStartup));
        var required = typeof(BookingCalendarAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        foreach (var name in new[] { SetProductBookingTool.TheName, FindBookingAvailabilityTool.TheName, AddBookingToCartTool.TheName })
        {
            Assert.True(tools.TryGetValue(name, out var tool), $"The tool '{name}' is not registered.");
            Assert.NotEqual(name, tool.Title);
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Bookings", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.False(tool.RequiresApproval);
        }

        Assert.True(calendarTools.ContainsKey(SyncBookingCalendarTool.TheName));
        Assert.Contains(CalendarsConstants.Features.Calendars, required.RequiredFeatureNames);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Contains(SetProductBookingTool.TheName, guards.Parts[nameof(BookingPart)].ToolNames);
    }

    [Fact]
    public void BookingsAgent_CarriesTheSetupTools_AndNotTheShopperTools()
    {
        // Act
        var services = new ServiceCollection();

        new CrestApps.OrchardCore.Bookings.AIAgentStartup(new PassThroughStringLocalizer<CrestApps.OrchardCore.Bookings.AIAgentStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[CrestApps.OrchardCore.Bookings.AIAgentStartup.AgentName];

        // Assert
        Assert.Equal(10, agent.ToolNames.Count);
        Assert.Contains(SetProductBookingTool.TheName, agent.ToolNames);
        Assert.Contains(SyncBookingCalendarTool.TheName, agent.ToolNames);
        Assert.DoesNotContain(AddBookingToCartTool.TheName, agent.ToolNames);
    }

    [Fact]
    public async Task SetProductBooking_RefusesACallerWhoIsNotSignedIn_OrMayNotEditTheProduct_AndChangesNothing()
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["productId"] = "tour", ["capacity"] = 20 };
        var noEdit = Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name);

        // Act
        var anonymous = await InvokeAsync(new SetProductBookingTool(), Build(signedIn: false), arguments);
        var refused = await InvokeAsync(new SetProductBookingTool(), noEdit, arguments);

        // Assert
        Assert.Equal(BookingsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(BookingsAIToolBase.NotAllowedMessage, refused);
        Assert.Contains(noEdit.GetRequiredService<FakeAuthorizationService>().Checks, check => check.Permission == CommonPermissions.EditContent.Name && ReferenceEquals(check.Resource, _product));
        Assert.Equal(8, _product.Get<BookingPart>(nameof(BookingPart)).Capacity);
        _contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetProductBooking_AppliesTheEditorsRules_AndSavesADraftWhenAsked()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(new SetProductBookingTool(), Build(), new()
        {
            ["productId"] = "tour",
            ["publish"] = false,
            ["kind"] = "timeSlot",
            ["capacity"] = 12,
            ["slotMinutes"] = 2,
            ["openingHours"] = System.Text.Json.JsonSerializer.SerializeToElement(new[] { new { day = "Saturday", opens = "10:00", closes = "16:00" } }),
            ["depositPercent"] = 20,
            ["cancellationFees"] = System.Text.Json.JsonSerializer.SerializeToElement(new[] { new { daysBefore = 7, feePercent = 50 } }),
        }));
        var part = _product.Get<BookingPart>(nameof(BookingPart));

        // Assert
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Equal(BookingKind.TimeSlot, part.Kind);
        Assert.Equal(12, part.Capacity);
        Assert.Equal(5, part.SlotMinutes);
        Assert.Equal(20m, part.DepositPercent);
        Assert.Equal(DayOfWeek.Saturday, Assert.Single(part.Hours).Day);
        Assert.Equal(50m, Assert.Single(part.CancellationTiers).FeePercent);
        _contentManager.Verify(manager => manager.SaveDraftAsync(_product), Times.Once);
        _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetProductBooking_RefusesWhatTheEditorWouldNotAccept_AndChangesNothing()
    {
        // Act
        var noHours = await InvokeAsync(new SetProductBookingTool(), Build(), new() { ["productId"] = "tour", ["kind"] = "timeSlot" });
        var deposit = await InvokeAsync(new SetProductBookingTool(), Build(), new() { ["productId"] = "tour", ["depositPercent"] = 100 });
        var badKind = await InvokeAsync(new SetProductBookingTool(), Build(), new() { ["productId"] = "tour", ["kind"] = "weekly" });
        var notBookable = await InvokeAsync(new SetProductBookingTool(), Build(), new() { ["productId"] = "missing", ["capacity"] = 3 });

        // Assert
        Assert.Equal("Nothing was changed: Open at least one day, with when its first slot starts and its last one ends.", noHours);
        Assert.Equal("Nothing was changed: Enter the deposit as a percent below 100, such as 15, or leave it empty to be paid in full.", deposit);
        Assert.Equal("Nothing was changed: kind must be departure, nightly or timeSlot.", badKind);
        Assert.StartsWith("Nothing was changed: no bookable product has the id 'missing'", notBookable, StringComparison.Ordinal);
        Assert.Equal(BookingKind.Departure, _product.Get<BookingPart>(nameof(BookingPart)).Kind);
        _contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public void BookingPartEditorRules_FillThenApply_KeepsThePart()
    {
        // Arrange
        var part = new BookingPart
        {
            Kind = BookingKind.Nightly,
            Capacity = 4,
            MinNights = 2,
            MaxNights = 7,
            WeekendPrice = 140m,
            DepositPercent = 15m,
            Occupancies = [new BookingOccupancy { Id = "double", Label = "Double room", People = 2, PriceAdjustment = 30m }],
            CancellationTiers = [new BookingCancellationTier { DaysBefore = 14, FeePercent = 25m }],
        };
        var model = new BookingPartViewModel();
        var copy = new BookingPart();

        // Act
        BookingPartEditorRules.Fill(part, model);
        var problems = BookingPartEditorRules.Apply(copy, model, new PassThroughStringLocalizer<BookingSetupAndShopperAIToolTests>());

        // Assert
        Assert.Empty(problems);
        Assert.Equal(BookingKind.Nightly, copy.Kind);
        Assert.Equal(140m, copy.WeekendPrice);
        Assert.Equal(15m, copy.DepositPercent);
        Assert.Equal("double", Assert.Single(copy.Occupancies).Id);
        Assert.Equal(25m, Assert.Single(copy.CancellationTiers).FeePercent);
    }

    [Fact]
    public async Task FindBookingAvailability_WorksForAGuest_AndChecksTheDates()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(new FindBookingAvailabilityTool(), Build(signedIn: false), new() { ["fromDate"] = "2026-12-09", ["people"] = 2 }));
        var badDate = await InvokeAsync(new FindBookingAvailabilityTool(), Build(signedIn: false), new() { ["fromDate"] = "9 December" });

        // Assert
        Assert.Empty(json.GetProperty("items").EnumerateArray());
        Assert.Equal("2026-12-10", json.GetProperty("toDate").GetString());
        Assert.Equal(2, json.GetProperty("people").GetInt32());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("note").GetString()));
        Assert.Equal("Nothing was found: give fromDate as yyyy-MM-dd.", badDate);
    }

    [Fact]
    public async Task AddBookingToCart_AddsTheDateAndOptionToTheCallersOwnCart()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(new AddBookingToCartTool(), Build(), new()
        {
            ["productId"] = "tour",
            ["date"] = "2026-12-09",
            ["optionId"] = "double",
            ["quantity"] = 2,
        }));

        // Assert
        Assert.True(json.GetProperty("added").GetBoolean());
        Assert.Equal(2, json.GetProperty("itemsInCart").GetInt32());
        Assert.Equal("2026-12-09", _postedDetails[BookingsConstants.Details.Date]);
        Assert.Equal("double", _postedDetails[BookingsConstants.Details.Occupancy]);
        Assert.False(_postedDetails.ContainsKey(BookingsConstants.Details.End));
        _carts.Verify(service => service.AddAsync("tour", null, null, 2, null, It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddBookingToCart_RefusesAProductThatIsNotBookable_AndPassesOnTheCartsRefusal()
    {
        // Arrange
        _carts.Setup(service => service.AddAsync("tour", null, null, It.IsAny<int>(), null, It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult.Failure(new LocalizedString("full", "Coastal hike is fully booked then. Choose another date.")));

        // Act
        var missing = await InvokeAsync(new AddBookingToCartTool(), Build(), new() { ["productId"] = "missing", ["date"] = "2026-12-09" });
        var full = await InvokeAsync(new AddBookingToCartTool(), Build(), new() { ["productId"] = "tour", ["date"] = "2026-12-09" });

        // Assert
        Assert.StartsWith("Nothing was added: the store has no bookable product with the id 'missing'", missing, StringComparison.Ordinal);
        Assert.Equal("Nothing was added: Coastal hike is fully booked then. Choose another date.", full);
    }

    [Fact]
    public async Task SyncBookingCalendar_NeedsManageBookings_AndTheCalendarsFeature()
    {
        // Act
        var refused = await InvokeAsync(new SyncBookingCalendarTool(), Build(authorize: (permission, _) => permission.Name != BookingsPermissions.ManageBookings.Name), []);
        var noCalendars = await InvokeAsync(new SyncBookingCalendarTool(), Build(), []);

        // Assert
        Assert.Equal(BookingsAIToolBase.NotAllowedMessage, refused);
        Assert.Equal("Nothing was synced: the Calendars feature is off, so there is no Bookings calendar.", noCalendars);
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var site = new Mock<ISite>();
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(_now);

        var session = Mock.Of<YesSqlSession>();
        var capacity = new BookingCapacityService(_slotStore.Object, _bookings.Object, session, new FakeDistributedLock(), siteService.Object, clock.Object, NullLogger<BookingCapacityService>.Instance);

        services.AddSingleton(_contentManager.Object);
        services.AddSingleton(_definitions.Object);
        services.AddSingleton(_carts.Object);
        services.AddSingleton(_slotStore.Object);
        services.AddSingleton(session);
        services.AddSingleton(capacity);
        services.AddSingleton(new BookingAvailabilitySearch(_definitions.Object, _contentManager.Object, capacity, _slotStore.Object, session));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(tool, services, arguments);

    private static (IReadOnlyDictionary<string, AIToolDefinitionEntry> Tools, AIContentPartGuardOptions Guards) Register(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(startupType));
        var startup = (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        var provider = services.BuildServiceProvider();

        return (provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools, provider.GetRequiredService<IOptions<AIContentPartGuardOptions>>().Value);
    }
}
