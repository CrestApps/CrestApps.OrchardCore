using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.AI;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements.AI;

/// <summary>
/// The agreement tools of the follow-up to PR 1334 (issue #1412, M9) change an agreement as the Agreements editor does:
/// <c>saveAgreement</c> applies only the fields given through the editor's rules and saves through the manager, which
/// numbers a new agreement; <c>cloneAgreement</c> copies one as a Draft with its own number; <c>deleteAgreement</c>
/// deletes only a Draft. All need Manage agreements.
/// </summary>
public sealed class AgreementToolsTests
{
    [Fact]
    public async Task SaveAgreement_CreatesADraft_WithItsNumber_InTheUsersTimeZone()
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var json = JsonElement.Parse(await InvokeAsync(kit, new SaveAgreementTool(), Manager(), new()
        {
            ["name"] = "Gold support",
            ["accountId"] = "contoso",
            ["startDate"] = "2026-12-01",
            ["hoursKind"] = "Block",
            ["hours"] = 20,
            ["roundingMinutes"] = 15,
        }));

        // Assert
        var agreement = json.GetProperty("agreement");
        var number = agreement.GetProperty("number").GetString();
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<AgreementStore>().FindByNumberAsync(number).AsTask());

        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.StartsWith(AgreementsConstants.NumberPrefix, number, StringComparison.Ordinal);
        Assert.Equal(AgreementStatus.Draft, stored.Status);
        Assert.Equal("contoso", stored.AccountId);
        Assert.Equal(new DateOnly(2026, 12, 1), stored.StartDate);
        Assert.Equal("America/Chicago", stored.TimeZoneId);
        Assert.Equal(AgreementHoursKind.Block, stored.Hours.Kind);
        Assert.Equal(20m, stored.Hours.Hours);
        Assert.Equal(15, stored.Hours.RoundingMinutes);
    }

    [Fact]
    public async Task SaveAgreement_ChangesOnlyTheFieldsGiven()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var existing = await kit.CreateAsync(item =>
        {
            item.Name = "Gold support";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.Notes = "Call first.";
            item.Hours = new AgreementHours { Kind = AgreementHoursKind.MonthlyAllowance, Hours = 8, RoundingMinutes = 6 };
        });

        // Act
        await InvokeAsync(kit, new SaveAgreementTool(), Manager(), new() { ["agreement"] = existing.Number, ["status"] = "Paused", ["endDate"] = "2027-01-31" });

        // Assert
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<AgreementStore>().FindByNumberAsync(existing.Number).AsTask());

        Assert.Equal(AgreementStatus.Paused, stored.Status);
        Assert.Equal(new DateOnly(2027, 1, 31), stored.EndDate);
        Assert.Equal("Gold support", stored.Name);
        Assert.Equal("Call first.", stored.Notes);
        Assert.Equal("contoso", stored.AccountId);
        Assert.Equal(AgreementHoursKind.MonthlyAllowance, stored.Hours.Kind);
        Assert.Equal(8m, stored.Hours.Hours);
        Assert.Equal(6, stored.Hours.RoundingMinutes);
    }

    [Theory]
    [InlineData("timeZoneId", "Mars/Olympus", "is not a known time zone")]
    [InlineData("accountId", "minutes", "no account you may see has the id 'minutes'")]
    [InlineData("status", "Archived", "status must be one of")]
    [InlineData("startDate", "12/01/2026", "startDate must be a day written yyyy-MM-dd")]
    [InlineData("hoursKind", "Block", "Enter the hours the agreement covers")]
    public async Task SaveAgreement_RefusesWhatTheEditorRefuses_AndSavesNothing(string field, string value, string expected)
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act
        var result = await InvokeAsync(kit, new SaveAgreementTool(), Manager(), new() { ["name"] = "Silver support", [field] = value });
        var count = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).Count());

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Tools_RefuseACallerWithoutManageAgreements_AndAnUnknownAgreement()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var viewer = CalendarTestHarness.User("viewer", AgreementsPermissions.ViewAgreements.Name);

        // Act
        var save = await InvokeAsync(kit, new SaveAgreementTool(), viewer, new() { ["name"] = "Gold" });
        var clone = await InvokeAsync(kit, new CloneAgreementTool(), viewer, new() { ["agreement"] = "SA-00001" });
        var delete = await InvokeAsync(kit, new DeleteAgreementTool(), viewer, new() { ["agreement"] = "SA-00001" });
        var anonymous = await InvokeAsync(kit, new SaveAgreementTool(), new ClaimsPrincipal(new ClaimsIdentity()), new() { ["name"] = "Gold" });
        var unknown = await InvokeAsync(kit, new DeleteAgreementTool(), Manager(), new() { ["agreement"] = "SA-99999" });

        // Assert
        Assert.Equal(AgreementsAIToolBase.NotAllowedMessage, save);
        Assert.Equal(AgreementsAIToolBase.NotAllowedMessage, clone);
        Assert.Equal(AgreementsAIToolBase.NotAllowedMessage, delete);
        Assert.Equal(AgreementsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(AgreementsAIToolBase.NotFoundMessage, unknown);
    }

    [Fact]
    public async Task CloneAgreement_CopiesItAsADraft_WithItsOwnNumber_AndTheRenewalPeriod()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var source = await kit.CreateAsync(item =>
        {
            item.Name = "Gold support";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.StartDate = new DateOnly(2026, 1, 1);
            item.EndDate = new DateOnly(2026, 12, 31);
            item.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 40, RoundingMinutes = 15 };
            item.ExpiringNotifiedUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        });

        // Act
        var json = JsonElement.Parse(await InvokeAsync(kit, new CloneAgreementTool(), Manager(), new()
        {
            ["agreement"] = source.Number,
            ["startDate"] = "2027-01-01",
            ["endDate"] = "2027-12-31",
        }));

        // Assert
        var number = json.GetProperty("agreement").GetProperty("number").GetString();
        var copy = await kit.Harness.RunAsync(services => services.GetRequiredService<AgreementStore>().FindByNumberAsync(number).AsTask());
        var original = await kit.Harness.RunAsync(services => services.GetRequiredService<AgreementStore>().FindByNumberAsync(source.Number).AsTask());

        Assert.NotEqual(source.Number, number);
        Assert.NotEqual(source.ItemId, copy.ItemId);
        Assert.Equal(AgreementStatus.Draft, copy.Status);
        Assert.Equal("Gold support (copy)", copy.Name);
        Assert.Equal("contoso", copy.AccountId);
        Assert.Equal(new DateOnly(2027, 1, 1), copy.StartDate);
        Assert.Equal(new DateOnly(2027, 12, 31), copy.EndDate);
        Assert.Equal(40m, copy.Hours.Hours);
        Assert.Null(copy.ExpiringNotifiedUtc);
        Assert.Equal(AgreementStatus.Active, original.Status);
    }

    [Fact]
    public async Task DeleteAgreement_DeletesADraft_AndRefusesAnyOther()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var draft = await kit.CreateAsync(item => item.Name = "Draft support");
        var active = await kit.CreateAsync(item =>
        {
            item.Name = "Active support";
            item.Status = AgreementStatus.Active;
        });

        // Act
        var deleted = JsonElement.Parse(await InvokeAsync(kit, new DeleteAgreementTool(), Manager(), new() { ["agreement"] = draft.Number }));
        var refused = await InvokeAsync(kit, new DeleteAgreementTool(), Manager(), new() { ["agreement"] = active.ItemId });
        var left = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).Select(agreement => agreement.Number).ToList());

        // Assert
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.StartsWith("Nothing was deleted: only a Draft agreement can be deleted", refused, StringComparison.Ordinal);
        Assert.Equal([active.Number], left);
    }

    private static ClaimsPrincipal Manager()
        => CalendarTestHarness.User("pat", AgreementsPermissions.ManageAgreements.Name, "ViewContent");

    private static Task<AgreementsTests.Kit> CreateAsync()
        => AgreementsTests.Kit.CreateAsync(services =>
        {
            var contentManager = new Mock<IContentManager>();
            var contoso = new ContentItem { ContentItemId = "contoso", ContentType = "Account", DisplayText = "Contoso Ltd" };
            var minutes = new ContentItem { ContentItemId = "minutes", ContentType = "Article", DisplayText = "Board minutes" };

            contoso.Weld(new AccountPart());
            contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
                .ReturnsAsync((string id, VersionOptions _) => id switch
                {
                    "contoso" => contoso,
                    "minutes" => minutes,
                    _ => null,
                });
            services.AddSingleton(contentManager.Object);

            var accountTypes = new Mock<IAccountContentTypeProvider>();
            accountTypes.Setup(provider => provider.IsAccountTypeAsync(It.IsAny<string>())).ReturnsAsync((string type) => type == "Account");
            services.AddSingleton(accountTypes.Object);

            var timeZone = new Mock<ITimeZone>();
            timeZone.Setup(zone => zone.TimeZoneId).Returns("America/Chicago");
            var localClock = new Mock<ILocalClock>();
            localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(timeZone.Object);
            services.AddSingleton(localClock.Object);

            services.AddScoped<TestUserAccessor>();
            services.AddScoped<IUserAccessor>(provider => provider.GetRequiredService<TestUserAccessor>());
        });

    private static Task<string> InvokeAsync(AgreementsTests.Kit kit, AIFunction tool, ClaimsPrincipal user, Dictionary<string, object> arguments)
        => kit.Harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestUserAccessor>().User = user;

            var result = await tool.InvokeAsync(
                new AIFunctionArguments(arguments.ToDictionary(pair => pair.Key, pair => (object)JsonSerializer.SerializeToElement(pair.Value))) { Services = services },
                TestContext.Current.CancellationToken);

            return result?.ToString();
        });

    private sealed class TestUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }
}
