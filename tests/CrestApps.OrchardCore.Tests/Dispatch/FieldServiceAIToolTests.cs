using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.AI;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The field service AI tools: they do not check permissions (a caller who is not signed in may run them), except that the
/// customer's "where is my technician" answers only for the caller's own phone number.
/// </summary>
public sealed class FieldServiceAIToolTests
{
    [Fact]
    public async Task WorkOrderCreate_GivesTheNumber_ForACallerWithoutTheManagePermission()
    {
        await using var kit = await DispatchKit.CreateAsync();

        var created = await InvokeAsync<WorkOrderCreateTool>(kit, CalendarTestHarness.User("viewer", WorkOrdersPermissions.ViewWorkOrders.Name), new()
        {
            ["summary"] = "No heat",
            ["priority"] = "Urgent",
            ["contactName"] = "Pat Customer",
            ["contactPhone"] = "(555) 010-0123",
            ["street"] = "1 Main St",
            ["city"] = "Boston",
        });
        var number = JsonElement.Parse(created).GetProperty("number").GetString();
        var status = await InvokeAsync<WorkOrderStatusTool>(kit, CalendarTestHarness.User("agent", WorkOrdersPermissions.ViewWorkOrders.Name), new() { ["number"] = number });

        Assert.StartsWith("WO-", number, StringComparison.Ordinal);
        Assert.Equal("Urgent", JsonElement.Parse(status).GetProperty("priority").GetString());
        Assert.Single(JsonElement.Parse(status).GetProperty("visits").EnumerateArray());
    }

    [Fact]
    public async Task WorkOrderStatus_RunsForACallerWhoIsNotSignedIn()
    {
        // Arrange
        await using var kit = await DispatchKit.CreateAsync();
        var (workOrder, _) = await kit.AddJobAsync("No heat", DispatchKit.Depot);

        // Act
        var status = await InvokeAsync<WorkOrderStatusTool>(kit, new ClaimsPrincipal(new ClaimsIdentity()), new() { ["number"] = workOrder.Number });

        // Assert
        Assert.Equal(workOrder.Number, JsonElement.Parse(status).GetProperty("number").GetString());
    }

    [Fact]
    public async Task TheDispatchAssistant_FindsATechnician_AndReschedulesTheVisit()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (workOrder, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot);
        var dispatcher = CalendarTestHarness.User("dispatcher", DispatchPermissions.ManageDispatch.Name);

        var candidates = await InvokeAsync<DispatchFindTechnicianTool>(kit, dispatcher, new() { ["number"] = workOrder.Number, ["date"] = "2026-11-09" });
        var moved = await InvokeAsync<DispatchRescheduleVisitTool>(kit, dispatcher, new() { ["number"] = visit.Number, ["technician"] = "ana field", ["start"] = "2026-11-09T10:00" });
        var tooLate = await InvokeAsync<DispatchRescheduleVisitTool>(kit, dispatcher, new() { ["number"] = visit.Number, ["start"] = "2026-11-09T21:00" });
        var after = Assert.Single(await kit.VisitsOfAsync(workOrder.ItemId));

        Assert.Equal("Ana Field", JsonElement.Parse(candidates).GetProperty("candidates")[0].GetProperty("name").GetString());
        Assert.Equal("2026-11-09T10:00", JsonElement.Parse(moved).GetProperty("start").GetString());
        Assert.True(JsonElement.Parse(tooLate).TryGetProperty("refused", out _));
        Assert.Equal(DispatchKit.Monday(10), after.StartUtc);
        Assert.Equal([ana.ItemId], after.WorkerIds);
    }

    [Fact]
    public async Task OptimizeAndExplain_Proposes_ThenAppliesOnlyTheApprovedMoves()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (workOrder, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot);
        var dispatcher = CalendarTestHarness.User("dispatcher", DispatchPermissions.ManageDispatch.Name);

        var proposal = await InvokeAsync<DispatchOptimizeTool>(kit, dispatcher, new() { ["date"] = "2026-11-09", ["includeUnscheduled"] = true });
        var untouched = Assert.Single(await kit.VisitsOfAsync(workOrder.ItemId));
        var applied = await InvokeAsync<DispatchOptimizeTool>(kit, dispatcher, new() { ["date"] = "2026-11-09", ["includeUnscheduled"] = true, ["apply"] = new[] { visit.Number } });

        Assert.Equal("Ana Field", JsonElement.Parse(proposal).GetProperty("moves")[0].GetProperty("to").GetString());
        Assert.Equal(VisitStatus.Unscheduled, untouched.Status);
        Assert.Equal([visit.ItemId], JsonElement.Parse(applied).GetProperty("applied").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(VisitStatus.Scheduled, Assert.Single(await kit.VisitsOfAsync(workOrder.ItemId)).Status);
    }

    [Fact]
    public async Task WhereIsMyTechnician_AnswersOnlyForTheNumberOfTheCustomerOnTheLine()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (_, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot, order => order.Contact = new WorkOrderContact { Name = "Pat", Phone = "+1 (555) 010-0123" });

        Assert.True((await kit.AssignAsync(visit, DispatchKit.Monday(10), ana)).Succeeded);

        // The number comes from the conversation; one the caller says is ignored.
        var caller = await InvokeOnTheLineAsync(kit, "+15550100123", new() { ["phone"] = "+15550199999" });
        var stranger = await InvokeOnTheLineAsync(kit, "+15550199999", new() { ["phone"] = "+15550100123" });

        // The same last ten digits in another country are another number.
        var abroad = await InvokeOnTheLineAsync(kit, "+445550100123", []);
        var found = JsonElement.Parse(caller).GetProperty("visits")[0];

        Assert.Equal("Ana", found.GetProperty("technician").GetString());
        Assert.Equal("Scheduled", found.GetProperty("status").GetString());
        Assert.False(found.TryGetProperty("address", out _));
        Assert.StartsWith("No upcoming visit", stranger, StringComparison.Ordinal);
        Assert.StartsWith("No upcoming visit", abroad, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhereIsMyTechnician_InAChat_TakesOnlyTheTrackingToken()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (_, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot, order => order.Contact = new WorkOrderContact { Name = "Pat", Phone = "+15550100123" });

        Assert.True((await kit.AssignAsync(visit, DispatchKit.Monday(10), ana)).Succeeded);

        var visitor = await InvokeAsync<WhereIsMyTechnicianTool>(kit, new ClaimsPrincipal(), new() { ["phone"] = "+15550100123" });
        var dispatcher = await InvokeAsync<WhereIsMyTechnicianTool>(kit, CalendarTestHarness.User("dispatcher", DispatchPermissions.ViewDispatch.Name), new() { ["phone"] = "+15550100123" });

        Assert.StartsWith("Ask the customer for the link", visitor, StringComparison.Ordinal);
        Assert.Equal("Ana", JsonElement.Parse(dispatcher).GetProperty("visits")[0].GetProperty("technician").GetString());
    }

    [Fact]
    public async Task WhereIsMyTechnician_ForAVisitorTheChannelPublished_IgnoresTheDispatcherWhoStartedTheTurn()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (_, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot, order => order.Contact = new WorkOrderContact { Name = "Pat", Phone = "+15550100123" });

        Assert.True((await kit.AssignAsync(visit, DispatchKit.Monday(10), ana)).Succeeded);

        // A dispatcher's request runs the turn, but the phone channel published the caller, a stranger, as a visitor.
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Phone, CustomerAddress = "+15550199999" });

        var result = await kit.Harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
            {
                User = CalendarTestHarness.User("dispatcher", DispatchPermissions.ViewDispatch.Name),
                RequestServices = services,
            };

            var published = new PublishedCallerServices(services, new ClaimsPrincipal(new ClaimsIdentity()));
            var tool = ActivatorUtilities.CreateInstance<WhereIsMyTechnicianTool>(services);
            var arguments = new AIFunctionArguments(new Dictionary<string, object> { ["phone"] = JsonSerializer.SerializeToElement("+15550100123") }) { Services = published };

            return (await tool.InvokeAsync(arguments))?.ToString();
        });

        Assert.StartsWith("No upcoming visit", result, StringComparison.Ordinal);
    }

    private static async Task<string> InvokeOnTheLineAsync(DispatchKit kit, string customerAddress, Dictionary<string, object> arguments)
    {
        using var conversation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Phone, CustomerAddress = customerAddress });

        return await InvokeAsync<WhereIsMyTechnicianTool>(kit, new ClaimsPrincipal(), arguments);
    }

    private static Task<string> InvokeAsync<TTool>(DispatchKit kit, ClaimsPrincipal user, Dictionary<string, object> arguments)
        where TTool : AIFunction
        => kit.Harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            var tool = ActivatorUtilities.CreateInstance<TTool>(services);
            var result = await tool.InvokeAsync(new AIFunctionArguments(arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value))) { Services = services });

            return result?.ToString();
        });

    // The services of a call whose caller the channel published through IUserAccessor.
    private sealed class PublishedCallerServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly IUserAccessor _userAccessor;

        public PublishedCallerServices(IServiceProvider services, ClaimsPrincipal caller)
        {
            _services = services;
            _userAccessor = new PublishedUserAccessor { User = caller };
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IUserAccessor) ? _userAccessor : _services.GetService(serviceType);
    }

    private sealed class PublishedUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }
}
