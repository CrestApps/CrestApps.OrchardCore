using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Api;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The field service API: a work order made once per Idempotency-Key, visits assigned and moved along through it, the
/// admin's permissions on every call, and the day optimized.
/// </summary>
public sealed class FieldServiceApiTests
{
    private static readonly JsonSerializerOptions _web = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AWorkOrder_IsCreatedOncePerIdempotencyKey_AndGetsItsVisit()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var user = CalendarTestHarness.User("office", WorkOrdersPermissions.ManageWorkOrders.Name, DispatchPermissions.ViewDispatch.Name);
        var body = $$"""{ "typeId": "{{kit.Type.ItemId}}", "summary": "No heat", "priority": "High", "contact": { "name": "Pat", "phone": "+15550100" } }""";

        var first = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.CreateWorkOrderAsync(Json(body), Context(services, user, idempotencyKey: "order-1")));
        var again = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.CreateWorkOrderAsync(Json(body), Context(services, user, idempotencyKey: "order-1")));
        var other = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.CreateWorkOrderAsync(Json(body), Context(services, user, idempotencyKey: "order-2")));
        var id = Value(first).GetProperty("itemId").GetString();
        var listed = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ListWorkOrdersAsync(null, true, "No heat", null, null, Context(services, user)), commit: false);
        var visits = await kit.VisitsOfAsync(id);

        Assert.Equal(201, Status(first));
        Assert.Equal(id, Value(again).GetProperty("itemId").GetString());
        Assert.NotEqual(id, Value(other).GetProperty("itemId").GetString());
        Assert.Equal(2, Value(listed).GetProperty("count").GetInt32());
        Assert.Equal(WorkOrderPriority.High, (await kit.WorkOrderAsync(id)).Priority);
        Assert.Single(visits);
    }

    [Fact]
    public async Task AVisit_IsAssignedAndMovedAlong_WithTheDispatchersPermission()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);

        var (workOrder, visit) = await kit.AddJobAsync("No heat", DispatchKit.Depot);
        var viewer = CalendarTestHarness.User("viewer", DispatchPermissions.ViewDispatch.Name);
        var dispatcher = CalendarTestHarness.User("dispatcher", DispatchPermissions.ManageDispatch.Name);
        var assign = $$"""{ "workerIds": ["{{ana.ItemId}}"], "startUtc": "{{DispatchKit.Monday(10):O}}" }""";

        var refused = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.AssignAsync(visit.ItemId, Context(services, viewer, assign)));
        var assigned = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.AssignAsync(visit.ItemId, Context(services, dispatcher, assign)));
        var enRoute = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ChangeVisitStatusAsync(visit.ItemId, Context(services, dispatcher, """{ "status": "EnRoute" }""")));
        var badMove = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ChangeVisitStatusAsync(visit.ItemId, Context(services, dispatcher, """{ "status": "Completed" }""")));
        var listed = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ListVisitsAsync(DispatchKit.Monday(0).ToString("O"), DispatchKit.Monday(23).ToString("O"), ana.ItemId, null, Context(services, viewer)), commit: false);

        Assert.Equal(403, Status(refused));
        Assert.Equal(200, Status(assigned));
        Assert.Equal(200, Status(enRoute));
        Assert.Equal(400, Status(badMove));
        Assert.Equal(VisitStatus.EnRoute, Assert.Single(await kit.VisitsOfAsync(workOrder.ItemId)).Status);
        Assert.Equal(visit.ItemId, Assert.Single(Value(listed).EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task TheDay_IsOptimizedThroughTheApi()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);
        await kit.AddJobAsync("No heat", DispatchKit.Depot);

        var dispatcher = CalendarTestHarness.User("dispatcher", DispatchPermissions.ManageDispatch.Name);
        var proposal = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.OptimizeAsync(Context(services, dispatcher, """{ "day": "2026-11-09", "includeUnscheduled": true }""")), commit: false);
        var moves = Value(proposal).GetProperty("moves");

        Assert.Equal(200, Status(proposal));
        Assert.Equal(ana.ItemId, Assert.Single(moves.EnumerateArray()).GetProperty("toWorkerId").GetString());
    }

    [Fact]
    public async Task TheBoard_GivesTheDaysTechnicians_Visits_AndTheOnesWaiting()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var ana = await kit.AddTechnicianAsync("Ana Field");

        await kit.PublishShiftsAsync(ana);
        kit.Now = DispatchKit.Monday(7);

        var (_, booked) = await kit.AddJobAsync("No heat", DispatchKit.Depot);
        var (_, waiting) = await kit.AddJobAsync("Leak", DispatchKit.Depot);

        Assert.True((await kit.AssignAsync(booked, DispatchKit.Monday(10), ana)).Succeeded);

        var viewer = CalendarTestHarness.User("viewer", DispatchPermissions.ViewDispatch.Name);
        var stranger = CalendarTestHarness.User("stranger");
        var board = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.BoardAsync("2026-11-09", null, Context(services, viewer)), commit: false);
        var refused = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.BoardAsync("2026-11-09", null, Context(services, stranger)), commit: false);
        var value = Value(board);
        var technician = Assert.Single(value.GetProperty("technicians").EnumerateArray());

        Assert.Equal(403, Status(refused));
        Assert.Equal("2026-11-09", value.GetProperty("day").GetString());
        Assert.Equal(("Ana Field", true), (technician.GetProperty("name").GetString(), technician.GetProperty("onShift").GetBoolean()));
        Assert.Equal(booked.ItemId, Assert.Single(value.GetProperty("visits").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(waiting.ItemId, Assert.Single(value.GetProperty("unscheduled").EnumerateArray()).GetProperty("id").GetString());
    }

    [Fact]
    public async Task TheChecklists_AreListedWithTheirQuestions()
    {
        await using var kit = await DispatchKit.CreateAsync();

        await kit.Harness.RunAsync(async services =>
        {
            var checklists = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<CrestApps.OrchardCore.WorkOrders.Core.Services.WorkOrderSettingManager<ChecklistTemplate>>(services);
            var checklist = await checklists.NewAsync();

            checklist.Name = "Boiler safety";
            checklist.Questions = [new ChecklistQuestion { Id = "flue", Text = "Flue clear?", Kind = ChecklistQuestionKind.YesNo, Required = true }];
            await checklists.CreateAsync(checklist);
        });

        var viewer = CalendarTestHarness.User("viewer", WorkOrdersPermissions.ViewWorkOrders.Name);
        var listed = Value(await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ListChecklistsAsync(Context(services, viewer)), commit: false));
        var checklist = Assert.Single(listed.EnumerateArray());

        Assert.Equal("Boiler safety", checklist.GetProperty("name").GetString());
        Assert.Equal("Flue clear?", Assert.Single(checklist.GetProperty("questions").EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task TheCreateRoute_RefusesAKeyUsedForAnotherBody()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var route = new CreateRoute(kit);
        var user = Office("office");

        var first = await route.SendAsync(user, Job(kit, "No heat"), "order-1");
        var again = await route.SendAsync(user, Job(kit, "No heat"), "order-1");
        var other = await route.SendAsync(user, Job(kit, "Leak"), "order-1");

        Assert.Equal((201, 201, 409), (first.Status, again.Status, other.Status));
        // A replayed answer reads like the first, enum names and all.
        Assert.True(JsonElement.DeepEquals(first.Body, again.Body));
        Assert.Equal(1, await CountAsync(kit, user));
    }

    [Fact]
    public async Task TwoCallersWithOneKey_EachGetTheirOwnWorkOrder()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var route = new CreateRoute(kit);

        var first = await route.SendAsync(Office("integration-a"), Job(kit, "No heat"), "order-1");
        var second = await route.SendAsync(Office("integration-b"), Job(kit, "No heat"), "order-1");

        Assert.Equal((201, 201), (first.Status, second.Status));
        Assert.NotEqual(first.Body.GetProperty("itemId").GetString(), second.Body.GetProperty("itemId").GetString());
        Assert.Equal(2, await CountAsync(kit, Office("integration-a")));
    }

    [Fact]
    public async Task KeysThatShareTheirStart_EachMakeTheirOwnWorkOrder()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var route = new CreateRoute(kit);
        var user = Office("office");
        var start = new string('k', 60);

        var first = await route.SendAsync(user, Job(kit, "No heat"), start + "-1");
        var second = await route.SendAsync(user, Job(kit, "No heat"), start + "-2");

        Assert.NotEqual(first.Body.GetProperty("itemId").GetString(), second.Body.GetProperty("itemId").GetString());
        Assert.Equal(2, await CountAsync(kit, user));
    }

    // The distributed cache forgets after a day, or a restart; the work order still remembers its key.
    [Fact]
    public async Task AKeyTheCacheForgot_StillGivesBackItsWorkOrder()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var user = Office("office");

        var first = await new CreateRoute(kit).SendAsync(user, Job(kit, "No heat"), "order-1");
        var again = await new CreateRoute(kit).SendAsync(user, Job(kit, "No heat"), "order-1");

        Assert.Equal(first.Body.GetProperty("itemId").GetString(), again.Body.GetProperty("itemId").GetString());
        Assert.Equal(1, await CountAsync(kit, user));
    }

    [Fact]
    public async Task ADayOutsideTheCalendar_IsABadRequest()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var user = CalendarTestHarness.User("dispatcher", DispatchPermissions.ViewDispatch.Name, DispatchPermissions.ManageDispatch.Name);

        var board = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.BoardAsync("9999-12-31", null, Context(services, user)), commit: false);
        var optimized = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.OptimizeAsync(Context(services, user, """{ "day": "9999-12-31" }""")), commit: false);

        Assert.Equal((400, 400), (Status(board), Status(optimized)));
    }

    // Two changes to one work order at once: the one that loses is told to try again.
    [Fact]
    public async Task AChangeThatCollidesWithAnother_IsAConflict()
    {
        var observer = new Mock<IWorkOrderObserver>();
        observer.Setup(o => o.OnEventAsync(It.IsAny<WorkOrder>(), WorkOrdersConstants.Events.StatusChanged, It.IsAny<IReadOnlyDictionary<string, object>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException(new Document()));
        await using var kit = await DispatchKit.CreateAsync(configure: services => services.AddSingleton(observer.Object));
        var user = Office("office");
        var (workOrder, _) = await kit.AddJobAsync("No heat", DispatchKit.Depot);

        var result = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ChangeWorkOrderStatusAsync(workOrder.ItemId, Context(services, user, """{ "status": "InProgress" }""")));

        Assert.Equal(409, Status(result));
        Assert.Equal(workOrder.Status, (await kit.WorkOrderAsync(workOrder.ItemId)).Status);
    }

    [Fact]
    public async Task AWorkOrderNamingARecordThatDoesntExist_IsNotMade()
    {
        var check = new Mock<IWorkOrderReferenceCheck>();
        check.Setup(c => c.CheckAsync(It.Is<WorkOrder>(w => w.CustomerId == "nobody"), It.IsAny<CancellationToken>())).ReturnsAsync(["The customer doesn't exist."]);
        check.Setup(c => c.CheckAsync(It.Is<WorkOrder>(w => w.CustomerId != "nobody"), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await using var kit = await DispatchKit.CreateAsync(configure: services => services.AddSingleton(check.Object));
        var route = new CreateRoute(kit);
        var user = Office("office");

        var refused = await route.SendAsync(user, $$"""{ "typeId": "{{kit.Type.ItemId}}", "summary": "No heat", "customerId": "nobody" }""", null);

        Assert.Equal(400, refused.Status);
        Assert.Equal(0, await CountAsync(kit, user));
    }

    // A client that doesn't name its body's type is still read, and one that may not create is told so whatever it sends.
    [Fact]
    public async Task TheCreateRoute_ReadsABodyThatNamesNoType_AndChecksThePermissionFirst()
    {
        await using var kit = await DispatchKit.CreateAsync();
        var route = new CreateRoute(kit);

        var plain = await route.SendAsync(Office("office"), Job(kit, "No heat"), null, declaresJson: false);
        var broken = await route.SendAsync(Office("office"), "{ not json", null);
        var refused = await route.SendAsync(CalendarTestHarness.User("viewer", WorkOrdersPermissions.ViewWorkOrders.Name), "{ not json", null);

        Assert.Equal((201, 400, 403), (plain.Status, broken.Status, refused.Status));
    }

    private static JsonRequestBody Json(string body) => new() { Json = JsonElement.Parse(body) };

    private static ClaimsPrincipal Office(string name)
        => CalendarTestHarness.User(name, WorkOrdersPermissions.ManageWorkOrders.Name, WorkOrdersPermissions.ViewWorkOrders.Name, DispatchPermissions.ViewDispatch.Name);

    private static string Job(DispatchKit kit, string summary)
        => $$"""{ "typeId": "{{kit.Type.ItemId}}", "summary": "{{summary}}" }""";

    private static async Task<int> CountAsync(DispatchKit kit, ClaimsPrincipal user)
    {
        var listed = await kit.Harness.RunAsync(services => FieldServiceApiEndpoints.ListWorkOrdersAsync(null, null, null, null, null, Context(services, user)), commit: false);

        return Value(listed).GetProperty("count").GetInt32();
    }

    // POST work-orders as the site maps it, with the route's filters, and a cache of its own.
    private sealed class CreateRoute
    {
        private static readonly Lazy<RouteEndpoint> _endpoint = new(Map);

        private readonly DispatchKit _kit;
        private readonly ServiceProvider _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDistributedCache>(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())))
            .AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance))
            .BuildServiceProvider();

        public CreateRoute(DispatchKit kit)
        {
            _kit = kit;
        }

        public Task<(int Status, JsonElement Body)> SendAsync(ClaimsPrincipal user, string body, string key, bool declaresJson = true)
            => _kit.Harness.RunAsync(async services =>
            {
                var context = Context(new Fallback(services, _services), user, body, key);

                context.Request.ContentType = declaresJson ? "application/json" : null;
                context.Request.Method = HttpMethods.Post;
                context.Request.Path = "/api/work-orders/v1/work-orders";
                context.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
                context.Response.Body = new MemoryStream();
                context.SetEndpoint(_endpoint.Value);

                await _endpoint.Value.RequestDelegate(context);

                context.Response.Body.Position = 0;

                return (context.Response.StatusCode, context.Response.Body.Length == 0 ? default : await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body));
            });

        private static RouteEndpoint Map()
        {
            var app = WebApplication.CreateSlimBuilder().Build();

            app.MapFieldServiceApi();

            return ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
                .Single(endpoint => endpoint.RoutePattern.RawText.TrimStart('/') == "api/work-orders/v1/work-orders"
                    && endpoint.Metadata.GetMetadata<IHttpMethodMetadata>().HttpMethods.Contains(HttpMethods.Post));
        }

        private sealed class Fallback(IServiceProvider first, IServiceProvider second) : IServiceProvider
        {
            public object GetService(Type serviceType)
                => serviceType == typeof(IDistributedCache) || serviceType == typeof(IDistributedLock)
                    ? second.GetService(serviceType)
                    : first.GetService(serviceType) ?? second.GetService(serviceType);
        }

        private sealed class HasBody : IHttpRequestBodyDetectionFeature
        {
            public bool CanHaveBody => true;
        }
    }

    private static DefaultHttpContext Context(IServiceProvider services, ClaimsPrincipal user, string body = null, string idempotencyKey = null)
    {
        var context = new DefaultHttpContext { User = user, RequestServices = services };

        if (body is not null)
        {
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            context.Request.ContentType = "application/json";
        }

        if (idempotencyKey is not null)
        {
            context.Request.Headers["Idempotency-Key"] = idempotencyKey;
        }

        return context;
    }

    private static int Status(IResult result) => result switch
    {
        ForbidHttpResult => 403,

        // A JSON result without a status is a 200.
        IStatusCodeHttpResult status => status.StatusCode ?? 200,
        _ => 0,
    };

    private static JsonElement Value(IResult result)
        => JsonSerializer.SerializeToElement(((IValueHttpResult)result).Value, _web);
}
