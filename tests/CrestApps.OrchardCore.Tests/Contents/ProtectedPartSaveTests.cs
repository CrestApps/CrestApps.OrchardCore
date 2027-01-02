using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Handlers;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Marketplace;
using CrestApps.OrchardCore.Marketplace.Handlers;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Handlers;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Subscriptions.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Users;
using YesSql;
using YesSql.Sql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Contents;

/// <summary>
/// The vendor a product is sold for, the roles a membership or a plan grants, and the staff of a course are changed only by
/// someone with the right to, whatever saves the item (review of 16 December, findings 1 to 3). With Orchard Core's
/// content manager, its part handlers and a real database, since each way around the checks came from how those work: a
/// part that can't be read ends the loop over the parts, a part the type doesn't have is never visited, and a restore
/// loads only the old version.
/// </summary>
public sealed class ProtectedPartSaveTests
{
    public static TheoryData<string> Kinds => [.. ProtectedValue.All.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantChangeIt(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act
        await site.ApiAsync(site.Payload("mine"));

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantChangeIt_WithAPartBeforeItThatCantBeRead(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act: the part handlers stop at the part before it, and Orchard Core still calls the item valid.
        await site.ApiAsync(site.Payload("mine", """ "IntroPart": { "Html": { "x": 1 } }, """));

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantAddIt_ToATypeWithoutThePart(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind, Site.TypeWithoutParts, arrange: false);
        await site.SaveAsManagerAsync(value: null);

        // Act
        await site.ApiAsync(site.Payload("mine"));
        await site.ToolAsync(site.Payload("mine"));

        // Assert
        Assert.Null(await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantChangeIt_WithDataThatCantBeRead(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);
        var value = ProtectedValue.All[kind];

        // Act
        await site.ApiAsync($$"""{ "ContentItemId": "{{site.ItemId}}", "ContentType": "{{site.ContentType}}", "{{value.PartName}}": { "{{value.PropertyName}}": { "x": 1 } } }""");

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantChangeIt_WithNamesInAnotherCase(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);
        var value = ProtectedValue.All[kind];

        // Act
        await site.ApiAsync(site.Payload("mine").Replace(value.PropertyName, value.PropertyName.ToLowerInvariant(), StringComparison.Ordinal));
        await site.ApiAsync(site.Payload("mine").Replace(value.PartName, value.PartName.ToLowerInvariant(), StringComparison.Ordinal));
        await site.ApiAsync(site.Payload("mine").Replace(value.PartName, value.PartName.ToUpperInvariant(), StringComparison.Ordinal).Replace(value.PropertyName, value.PropertyName.ToLowerInvariant(), StringComparison.Ordinal));

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_CantChangeIt_WithTheSameNameTwice(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);
        var value = ProtectedValue.All[kind];
        string Both(string first, string firstName, string second, string secondName, bool twoParts)
            => $$"""{ "ContentItemId": "{{site.ItemId}}", "ContentType": "{{site.ContentType}}", """ + (twoParts
                ? $$""" "{{firstName}}": { "{{value.PropertyName}}": {{value.ToJson(first)}} }, "{{secondName}}": { "{{value.PropertyName}}": {{value.ToJson(second)}} } }"""
                : $$""" "{{value.PartName}}": { "{{firstName}}": {{value.ToJson(first)}}, "{{secondName}}": {{value.ToJson(second)}} } }""");

        // Act: one name holds the stored value and the other a new one, so a check that reads the first and a purchase that
        // reads the second would disagree.
        foreach (var name in new[] { value.PropertyName, value.PartName })
        {
            var other = name.ToLowerInvariant();

            foreach (var json in new[] { Both("new", name, "mine", other, twoParts: name == value.PartName), Both("mine", other, "new", name, twoParts: name == value.PartName) })
            {
                // Orchard Core's merge throws on a name given twice within a part, and nothing is saved.
                var refused = await Record.ExceptionAsync(() => site.ApiAsync(json));

                Assert.True(refused is null or ArgumentException, refused?.ToString());
                Assert.Equal("new", await site.PublishedValueAsync());
            }
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task RestoringAnOldVersion_DoesNotBringItBack(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act
        await site.AsEditorAsync(services => Site.InvokeAsync(new RestoreContentItemVersionTool(), services, new() { ["contentItemVersionId"] = site.OldVersionId }));
        await site.AsEditorAsync(services => Site.InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = site.ItemId }));

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task RestoringAnAuditTrailSnapshot_DoesNotBringItBack(string kind)
    {
        // A snapshot says it is the latest and published version, as it was when it was taken, and a type that keeps no
        // versions has one version id for all its snapshots.
        foreach (var type in new[] { Site.Type, Site.TypeWithoutVersions })
        {
            // Arrange
            await using var site = await Site.CreateAsync(kind, type);

            // Act: the steps of the audit trail's Restore.
            await site.AsEditorAsync(async services =>
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                var snapshot = await contentManager.LoadAsync(JsonSerializer.Deserialize<ContentItem>(site.OldSnapshot));

                Assert.True(snapshot.Latest && snapshot.Published);

                return (await contentManager.RestoreAsync(snapshot)).Succeeded.ToString();
            });
            await site.AsEditorAsync(services => Site.InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = site.ItemId }));

            // Assert
            Assert.Equal("new", await site.PublishedValueAsync());
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ReadingTheOldVersionsFirst_ChangesNothing(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act: the tool calls of one chat message share one scope.
        await site.AsEditorAsync(async services =>
        {
            await Site.InvokeAsync(new ListContentItemVersionsTool(), services, new() { ["contentItemId"] = site.ItemId });

            return await Site.InvokeAsync(new CreateOrUpdateContentTool(), services, new() { ["contentItem"] = site.Payload("old"), ["isDraft"] = false });
        });
        var edited = await site.AsEditorAsync(async services =>
        {
            await Site.InvokeAsync(new ListContentItemVersionsTool(), services, new() { ["contentItemId"] = site.ItemId });

            return await Site.InvokeAsync(new CreateOrUpdateContentTool(), services, new() { ["contentItem"] = site.Retitle(), ["isDraft"] = false });
        });

        // Assert
        var published = await site.PublishedAsync();

        Assert.Contains("successfully published", edited, StringComparison.Ordinal);
        Assert.Equal("Retitled", published.DisplayText);
        Assert.Equal("new", ProtectedValue.All[kind].Get(published));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ATypeWithoutVersions_IsHeldToTheSameRule(string kind)
    {
        // Arrange: the item is edited in place, so the stored document is the one being changed.
        await using var site = await Site.CreateAsync(kind, Site.TypeWithoutVersions);

        // Act
        await site.ApiAsync(site.Payload("mine"));
        var edited = await site.ApiAsync(site.Retitle());

        // Assert
        var published = await site.PublishedAsync();

        Assert.Equal("published", edited);
        Assert.Equal("Retitled", published.DisplayText);
        Assert.Equal("new", ProtectedValue.All[kind].Get(published));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnEditor_PublishesADraftWithTheValueSomeoneWithTheRightChose(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);
        await site.SaveAsManagerAsync("draft", publish: false);

        // Act
        var edited = await site.ApiAsync(site.Retitle());

        // Assert
        var published = await site.PublishedAsync();

        Assert.Equal("published", edited);
        Assert.Equal("Retitled", published.DisplayText);
        Assert.Equal("draft", ProtectedValue.All[kind].Get(published));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task AnImport_IsHeldToTheSameRule_AndMayLeaveItAsItIs(string kind)
    {
        // Arrange: a new version of the item, as an import file or a recipe brings it.
        await using var site = await Site.CreateAsync(kind);

        // Act
        await site.ImportAsync("mine", "Changed");
        var afterChange = await site.PublishedValueAsync();
        var imported = await site.ImportAsync("new", "Imported");

        // Assert
        var published = await site.PublishedAsync();

        Assert.Equal("new", afterChange);
        Assert.Equal("imported", imported);
        Assert.Equal("Imported", published.DisplayText);
        Assert.Equal("new", ProtectedValue.All[kind].Get(published));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ANewItem_CantCarryIt(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act
        var answer = await site.ToolAsync(ProtectedValue.All[kind].Json("mine", $$""" "ContentType": "{{site.ContentType}}", "DisplayText": "Another", """));

        // Assert: a course is created without its staff, and the others are refused.
        var another = (await site.StoredAsync()).SingleOrDefault(item => item.DisplayText == "Another");

        Assert.Equal(kind == ProtectedValue.CourseStaff, another is not null);
        Assert.Equal(kind != ProtectedValue.CourseStaff, answer.Contains("Unable to create", StringComparison.Ordinal));
        Assert.Null(another is null ? null : ProtectedValue.All[kind].Get(another));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task RestoringADeletedItem_KeepsWhatItHeldLast(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);
        var last = JsonSerializer.Serialize(await site.PublishedAsync());

        await site.AsManagerAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.RemoveAsync(await contentManager.GetAsync(site.ItemId, VersionOptions.Latest));

            return string.Empty;
        });

        // Act
        await site.AsEditorAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var snapshot = await contentManager.LoadAsync(JsonSerializer.Deserialize<ContentItem>(last));
            await contentManager.RestoreAsync(snapshot);

            return await Site.InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = site.ItemId });
        });

        // Assert
        Assert.Equal("new", await site.PublishedValueAsync());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task SomeoneWithTheRight_AndTheSiteItself_ChangeIt(string kind)
    {
        // Arrange
        await using var site = await Site.CreateAsync(kind);

        // Act
        await site.ApiAsync(site.Payload("chosen"), Site.Manager);
        var byManager = await site.PublishedValueAsync();

        // Setup, a background task or a remote deployment has no signed-in user.
        await site.ApiAsync(site.Payload("configured"), caller: null);

        // Assert
        Assert.Equal("chosen", byManager);
        Assert.Equal("configured", await site.PublishedValueAsync());
    }

    // A value that needs a right of its own: which part holds it, and how to write it and read it as the purchase or the
    // course does.
    private sealed record ProtectedValue(string PartName, string PropertyName, Func<string, string> ToJson, Func<ContentItem, string> Get, Action<ContentItem, string> Set)
    {
        public const string CourseStaff = "course staff";

        public static readonly IReadOnlyDictionary<string, ProtectedValue> All = new Dictionary<string, ProtectedValue>
        {
            ["vendor"] = new(nameof(VendorPart), nameof(VendorPart.VendorId), value => $"\"{value}\"",
                item => item.TryGet<VendorPart>(out var part) ? part.VendorId : null,
                (item, value) => item.Alter<VendorPart>(part => part.VendorId = value)),
            ["membership roles"] = new(nameof(MembershipPart), nameof(MembershipPart.RoleNames), value => $"[\"{value}\"]",
                item => item.TryGet<MembershipPart>(out var part) ? part.RoleNames?.SingleOrDefault() : null,
                (item, value) => item.Alter<MembershipPart>(part => part.RoleNames = [value])),
            ["plan roles"] = new(nameof(SubscriptionEntitlementPart), nameof(SubscriptionEntitlementPart.RoleNames), value => $"[\"{value}\"]",
                item => item.TryGet<SubscriptionEntitlementPart>(out var part) ? part.RoleNames?.SingleOrDefault() : null,
                (item, value) => item.Alter<SubscriptionEntitlementPart>(part => part.RoleNames = [value])),
            [CourseStaff] = new(nameof(CoursePart), nameof(CoursePart.Staff), value => $$"""[{ "UserId": "{{value}}", "Role": "{{LearningConstants.CourseStaffRoles.Instructor}}" }]""",
                item => item.TryGet<CoursePart>(out var part) ? part.Staff?.SingleOrDefault()?.UserId : null,
                (item, value) => item.Alter<CoursePart>(part => part.Staff = [new CourseStaffMember { UserId = value, Role = LearningConstants.CourseStaffRoles.Instructor }])),
        };

        public string Json(string value, string before)
            => $$"""{ {{before}} "{{PartName}}": { "{{PropertyName}}": {{ToJson(value)}} } }""";
    }

    private sealed class Site : IAsyncDisposable
    {
        public const string Type = "Sold";
        public const string TypeWithoutVersions = "SoldWithoutVersions";
        public const string TypeWithoutParts = "Plain";

        public static readonly ClaimsPrincipal Manager = CalendarTestHarness.User("manager");

        private static readonly ClaimsPrincipal _editor = CalendarTestHarness.User("editor");

        private static readonly HashSet<string> _managersOnly = new(StringComparer.Ordinal)
        {
            MarketplacePermissions.ManageMarketplace.Name,
            MembershipsPermissions.ManageMemberships.Name,
            UsersPermissions.AssignRoleToUsers.Name,
            LearningPermissions.ManageCourses.Name,
            LearningPermissions.ManageOwnCourses.Name,
        };

        private readonly CalendarTestHarness _harness;
        private readonly ProtectedValue _value;
        private readonly Caller _caller;

        private Site(CalendarTestHarness harness, ProtectedValue value, string contentType, Caller caller)
        {
            _harness = harness;
            _value = value;
            _caller = caller;
            ContentType = contentType;
        }

        public string ContentType { get; }

        public string ItemId { get; private set; }

        public string OldVersionId { get; private set; }

        public string OldSnapshot { get; private set; }

        public static async Task<Site> CreateAsync(string kind, string contentType = Type, bool arrange = true)
        {
            var caller = new Caller();
            var harness = await CalendarTestHarness.CreateAsync(services => AddServices(services, caller), CreateSchemaAsync, [new ContentItemIndexProvider()]);
            var site = new Site(harness, ProtectedValue.All[kind], contentType, caller);

            if (arrange)
            {
                // It held "old", and someone with the right to changed it to "new".
                await site.SaveAsManagerAsync("old");
                var old = await site.PublishedAsync();
                site.OldVersionId = old.ContentItemVersionId;
                site.OldSnapshot = JsonSerializer.Serialize(old);
                await site.SaveAsManagerAsync("new");
            }

            return site;
        }

        public string Payload(string value, string before = "")
            => _value.Json(value, $$""" "ContentItemId": "{{ItemId}}", "ContentType": "{{ContentType}}", {{before}} """);

        public string Retitle()
            => $$"""{ "ContentItemId": "{{ItemId}}", "ContentType": "{{ContentType}}", "DisplayText": "Retitled" }""";

        public Task<string> SaveAsManagerAsync(string value, bool publish = true)
            => AsManagerAsync(async services =>
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                var item = ItemId is null ? await contentManager.NewAsync(ContentType) : await contentManager.GetAsync(ItemId, VersionOptions.DraftRequired);

                if (value is not null)
                {
                    _value.Set(item, value);
                }

                if (ItemId is null)
                {
                    item.DisplayText = "Original";
                    await contentManager.CreateAsync(item, VersionOptions.Draft);
                }
                else
                {
                    await contentManager.UpdateAsync(item);
                }

                Assert.True((await contentManager.ValidateAsync(item)).Succeeded);

                if (publish)
                {
                    await contentManager.PublishAsync(item);
                }

                return ItemId = item.ContentItemId;
            });

        // The steps of Orchard Core's POST api/content for an item that exists.
        public Task<string> ApiAsync(string json)
            => ApiAsync(json, _editor);

        public Task<string> ApiAsync(string json, ClaimsPrincipal caller)
            => RunAsync(caller, async services =>
            {
                var contentManager = services.GetRequiredService<IContentManager>();
                var item = await contentManager.GetAsync(ItemId, VersionOptions.DraftRequired);
                item.Merge(JsonSerializer.Deserialize<ContentItem>(json), new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                await contentManager.UpdateAsync(item);

                if (!(await contentManager.ValidateAsync(item)).Succeeded)
                {
                    await services.GetRequiredService<YSession>().CancelAsync();

                    return "refused";
                }

                await contentManager.PublishAsync(item);

                return "published";
            });

        public Task<string> ToolAsync(string json)
            => AsEditorAsync(services => InvokeAsync(new CreateOrUpdateContentTool(), services, new() { ["contentItem"] = json, ["isDraft"] = false }));

        public Task<string> ImportAsync(string value, string displayText)
            => AsEditorAsync(async services =>
            {
                var imported = JsonSerializer.Deserialize<ContentItem>(JsonSerializer.Serialize(await PublishedAsync()));
                imported.ContentItemVersionId = global::OrchardCore.IdGenerator.GenerateId();
                imported.DisplayText = displayText;
                _value.Set(imported, value);

                try
                {
                    await services.GetRequiredService<IContentManager>().ImportAsync([imported]);
                }
                catch (ValidationException)
                {
                    return "refused";
                }

                return "imported";
            });

        public Task<string> AsEditorAsync(Func<IServiceProvider, Task<string>> work)
            => RunAsync(_editor, work);

        public Task<string> AsManagerAsync(Func<IServiceProvider, Task<string>> work)
            => RunAsync(Manager, work);

        public static async Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, Dictionary<string, object> arguments)
            => (await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken))?.ToString();

        public Task<List<ContentItem>> StoredAsync()
            => _harness.RunAsync(async services => (await services.GetRequiredService<YSession>().Query<ContentItem, ContentItemIndex>().ListAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);

        public async Task<ContentItem> PublishedAsync()
            => Assert.Single(await StoredAsync(), item => item.ContentItemId == ItemId && item.Published);

        public async Task<string> PublishedValueAsync()
            => _value.Get(await PublishedAsync());

        public ValueTask DisposeAsync()
            => _harness.DisposeAsync();

        private async Task<string> RunAsync(ClaimsPrincipal caller, Func<IServiceProvider, Task<string>> work)
        {
            _caller.User = caller;

            return await _harness.RunAsync(work);
        }

        private static void AddServices(IServiceCollection services, Caller caller)
        {
            var ids = new Mock<global::OrchardCore.Entities.IIdGenerator>();
            ids.Setup(generator => generator.GenerateUniqueId()).Returns(global::OrchardCore.IdGenerator.GenerateId);

            services
                .AddSingleton<IUserAccessor>(caller)
                .AddSingleton(Mock.Of<IHttpContextAccessor>())
                .AddSingleton(new UserManager<IUser>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null))
                .AddSingleton(new FakeAuthorizationService((permission, _) => caller.User == Manager || !_managersOnly.Contains(permission.Name)))
                .AddSingleton(Mock.Of<ICourseStructureService>())
                .AddScoped<IAuthorizationService, AuthorizationThatNeedsContent>()
                .AddScoped<CourseSettingsPolicy>()
                .AddScoped(sp => new Lazy<CourseSettingsPolicy>(sp.GetRequiredService<CourseSettingsPolicy>))
                .AddSingleton(Mock.Of<ILocalClock>())
                .AddSingleton(Mock.Of<IUpdateModelAccessor>())
                .AddSingleton(ids.Object)
                .AddSingleton<IContentItemPayloadAssistanceService>(new ValidPayload())
                .AddScoped<ContentItemPreparationService>()
                .AddSingleton(Definitions())
                .AddContentManagement();

            services.AddContentPart<IntroPart>();
            AddGuards(services);
        }

        // As the modules register them.
        private static void AddGuards(IServiceCollection services)
        {
            services.AddContentPart<VendorPart>();
            services.AddContentPart<MembershipPart>();
            services.AddContentPart<SubscriptionEntitlementPart>();
            services.AddContentPart<CoursePart>();
            services.AddProtectedPartHandler<VendorPartHandler>();
            services.AddProtectedPartHandler<MembershipPartRolesHandler>();
            services.AddProtectedPartHandler<SubscriptionEntitlementPartRolesHandler>();
            services.AddProtectedPartHandler<CourseSettingsGuardHandler>();
        }

        private static IContentDefinitionManager Definitions()
        {
            string[] parts = [nameof(IntroPart), nameof(VendorPart), nameof(MembershipPart), nameof(SubscriptionEntitlementPart), nameof(CoursePart)];
            var definitions = new Mock<IContentDefinitionManager>();

            foreach (var (name, versionable, names) in new[] { (Type, true, parts), (TypeWithoutVersions, false, parts), (TypeWithoutParts, true, parts[..1]) })
            {
                definitions.Setup(manager => manager.GetTypeDefinitionAsync(name)).ReturnsAsync(new ContentTypeDefinition(
                    name,
                    name,
                    names.Select(part => new ContentTypePartDefinition(part, new ContentPartDefinition(part), [])),
                    new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = versionable, ["Draftable"] = true } }));
            }

            return definitions.Object;
        }

        private static Task CreateSchemaAsync(ISchemaBuilder schema)
            => schema.CreateMapIndexTableAsync<ContentItemIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("ContentItemVersionId", column => column.WithLength(26))
                .Column<bool>("Latest")
                .Column<bool>("Published")
                .Column<string>("ContentType", column => column.WithLength(255))
                .Column<DateTime>("ModifiedUtc", column => column.Nullable())
                .Column<DateTime>("PublishedUtc", column => column.Nullable())
                .Column<DateTime>("CreatedUtc", column => column.Nullable())
                .Column<string>("Owner", column => column.Nullable().WithLength(255))
                .Column<string>("Author", column => column.Nullable().WithLength(255))
                .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));
    }

    // A part before the protected ones, whose data may not be readable.
    public sealed class IntroPart : ContentPart
    {
        public string Html { get; set; }
    }

    private sealed class Caller : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    // Many authorization handlers read content, so the content manager must be built without the authorization service.
    private sealed class AuthorizationThatNeedsContent(IContentManager contentManager, FakeAuthorizationService authorization) : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            Assert.NotNull(contentManager);

            return authorization.AuthorizeAsync(user, resource, requirements);
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => authorization.AuthorizeAsync(user, resource, policyName);
    }

    private sealed class ValidPayload : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(ContentTypeDefinition contentDefinition, JsonNode inputNode, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ContentItemPayloadValidationResult(true, [], [], null));

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult("Send the whole item.");
    }
}
