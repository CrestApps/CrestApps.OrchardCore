using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.AI;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Reports;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests what an AI agent and a report are told about the decisions of the calling rules.
/// </summary>
public sealed class OutboundDecisionReadersTests
{
    private static readonly ClaimsPrincipal _user = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Maria")], "Test"));

    [Fact]
    public async Task ANumberAtNight_IsCheckedForAnAgent_WithTheReasonAndTheFirstTime_AndNothingIsKept()
    {
        // Arrange: 10:30 in the evening in Florida; a caller in Florida may be on Central time.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        site.Sources.Add(OutboundNumberCheck.CallSourceKey, source => source.Technology = OutboundTechnology.HumanDialed);
        site.NowUtc = new DateTime(2026, 11, 11, 3, 30, 0, DateTimeKind.Utc);
        await using var node = site.CreateNode();
        await using var services = CreateServices(node);

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeCheckedAsync(new CheckCallingRulesTool(), services, new()
        {
            ["number"] = "(305) 555-0101",
            ["way"] = "callByPerson",
            ["callerId"] = OutboundRulesKit.OwnNumber.Value,
        }));

        // Assert
        Assert.Equal(nameof(OutboundOutcome.NotBefore), json.GetProperty("outcome").GetString());
        Assert.Equal("Marketing", json.GetProperty("purpose").GetString());
        Assert.StartsWith("2026-11-11T14:00", json.GetProperty("firstPossible").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("reason").GetString()));
        Assert.NotEmpty(json.GetProperty("against").EnumerateArray());
        Assert.Empty(await site.ListAsync(cancellationToken));
    }

    [Theory]
    [InlineData("number", "not a number")]
    [InlineData("way", "Fax")]
    [InlineData("way", "77")]
    [InlineData("purpose", "ComplianceReply")]
    [InlineData("callerId", "not a number")]
    public async Task AnAnswerThatCantBeRead_ChecksNothing(string name, string value)
    {
        // Arrange: a purpose the rules are softer for can't be claimed by an agent either.
        await using var site = await OutboundRulesSite.CreateAsync(TestContext.Current.CancellationToken);
        await using var node = site.CreateNode();
        await using var services = CreateServices(node);
        var arguments = new Dictionary<string, object> { ["number"] = "+13055550101", [name] = value };

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new CheckCallingRulesTool(), services, arguments);

        // Assert
        Assert.StartsWith("Nothing was checked:", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decisions_AreListedForAnAgent_AndOneIsToldWhole()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await DecideAsync(site, node, cancellationToken);
        await using var services = CreateServices(node);

        // Act
        var refused = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeCheckedAsync(new ListOutboundDecisionsTool(), services, new()
        {
            ["number"] = "+13055550102",
            ["outcome"] = "notBefore",
        }));
        var whole = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListOutboundDecisionsTool(), services, new()
        {
            ["id"] = refused.GetProperty("items")[0].GetProperty("id").GetString(),
        }));
        var missing = await AgentToolTestContext.InvokeAsync(new ListOutboundDecisionsTool(), services, new() { ["id"] = "none" });

        // Assert
        Assert.Equal(1, refused.GetProperty("total").GetInt32());
        Assert.False(refused.GetProperty("truncated").GetBoolean());
        Assert.Contains(whole.GetProperty("rules").EnumerateArray(), rule => rule.GetProperty("outcome").GetString() == nameof(OutboundOutcome.NotBefore));
        Assert.NotEmpty(whole.GetProperty("known").EnumerateArray());
        Assert.NotEqual(JsonValueKind.Null, whole.GetProperty("possibleFrom").ValueKind);
        Assert.Contains("No decision has the id 'none'", missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CheckCallingRulesTool.TheName)]
    [InlineData(ListOutboundDecisionsTool.TheName)]
    public async Task OnlyWhoMaySeeTheDecisions_IsToldAboutThem(string toolName)
    {
        // Arrange
        await using var site = await OutboundRulesSite.CreateAsync(TestContext.Current.CancellationToken);
        await using var node = site.CreateNode();
        await using var allowed = CreateServices(node);
        await using var refused = CreateServices(node, permission => permission.Name != OutboundRulesPermissions.ViewOutboundDecisions.Name);

        // Act & Assert
        Assert.True((await AIToolAccessTestServices.DecideAsync(toolName, allowed, new() { ["number"] = "+13055550101" })).IsAllowed);
        Assert.False((await AIToolAccessTestServices.DecideAsync(toolName, refused, new() { ["number"] = "+13055550101" })).IsAllowed);
    }

    [Fact]
    public async Task AReport_CountsTheRefusals_AndListsEveryOverride()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var node = site.CreateNode();
        await DecideAsync(site, node, cancellationToken);
        await SetAsideTwiceAsync(site, "night", cancellationToken);

        await using var session = site.Store.CreateSession();
        var source = CreateSource(session, canView: true);

        // Act
        var decisions = await ReportDesignerTestServices.ReadAsync(source, Query(OutboundRulesReportDataSets.Decisions), cancellationToken);
        var overrides = await ReportDesignerTestServices.ReadAsync(source, Query(OutboundRulesReportDataSets.Overrides), cancellationToken);

        // Assert
        Assert.Equal([nameof(OutboundOutcome.NotBefore), nameof(OutboundOutcome.Allowed)], Column(decisions, "OutcomeName"));
        Assert.Equal([true, false], Column(decisions, "HasOverride"));
        Assert.Equal("+13055550102", Column(decisions, "PhoneNumber")[0]);
        Assert.NotNull(Column(decisions, "Reason")[0]);
        Assert.Null(Column(decisions, "Reason")[1]);
        Assert.NotNull(Column(decisions, "Place")[0]);
        Assert.Equal(["She asked for the call.", "She asked again."], Column(overrides, "Reason"));
        Assert.Equal([true, false], Column(overrides, "IsUsed"));
        Assert.Equal(Column(decisions, "DecisionId")[0], Column(overrides, "DecisionId")[1]);
    }

    [Fact]
    public async Task AReport_IsEmpty_ForWhoMayNotSeeTheDecisions()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await OutboundRulesSite.CreateAsync(cancellationToken);
        await using var session = site.Store.CreateSession();
        var source = CreateSource(session, canView: false);

        // Act & Assert
        Assert.Empty(await source.GetDataSetsAsync(new DataSourceContext { User = _user }, cancellationToken));
        Assert.Null(await source.GetSchemaAsync(OutboundRulesReportDataSets.Decisions, new DataSourceContext { User = _user }, cancellationToken));
    }

    private static async Task DecideAsync(OutboundRulesSite site, OutboundRulesSite.Node node, CancellationToken cancellationToken)
    {
        var call = OutboundRulesKit.Selling() with { SourceKey = OutboundRulesSite.SourceKey, AttemptKey = "noon" };
        await node.Gate.AuthorizeAsync(call, cancellationToken: cancellationToken);
        site.NowUtc = site.NowUtc.AddHours(11);
        await node.Gate.AuthorizeAsync(call with { AttemptKey = "night", Destination = PhoneNumber.FromE164("+13055550102") }, cancellationToken: cancellationToken);
    }

    private static async Task SetAsideTwiceAsync(OutboundRulesSite site, string attemptKey, CancellationToken cancellationToken)
    {
        await using var session = site.Store.CreateSession();
        var record = await new OutboundDecisionStore(site.Store, session, TimeProvider.System).FindAsync(attemptKey, cancellationToken);
        record.Overrides =
        [
            new() { RuleId = record.RuleId, Reason = "She asked for the call.", UserId = "user-1", UserName = "Maria", CreatedUtc = site.NowUtc, UsedUtc = site.NowUtc },
            new() { RuleId = record.RuleId, Reason = "She asked again.", UserId = "user-1", UserName = "Maria", CreatedUtc = site.NowUtc },
        ];
        await session.SaveAsync(record, false, OutboundRulesConstants.CollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private static ServiceProvider CreateServices(OutboundRulesSite.Node node, Func<Permission, bool> authorize = null)
    {
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(item => item.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

        var names = OutboundRulesKit.CreateNames();
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => authorize?.Invoke(permission) ?? true);
        new AIToolsStartup(new PassThroughStringLocalizer<AIToolsStartup>()).ConfigureServices(services);
        services.AddSingleton<IPhoneNumberService>(new DefaultPhoneNumberService());
        services.AddSingleton(names);
        services.AddSingleton(new OutboundNumberCheck(node.Gate));
        services.AddSingleton<IOutboundDecisionStore>(node.Decisions);
        services.AddSingleton<IOutboundDecisionDescriber>(new OutboundDecisionDescriber(Mock.Of<ILocalClock>(), new PassThroughStringLocalizer<OutboundDecisionDescriber>()));
        services.AddSingleton(localClock.Object);
        services.AddSingleton(new OutboundFactTexts(names, localClock.Object, new PassThroughStringLocalizer<OutboundFactTexts>()));

        return services.BuildServiceProvider();
    }

    private static OutboundRulesReportDataSource CreateSource(ISession session, bool canView)
    {
        var authorization = new FakeAuthorizationService((permission, _) => canView && permission.Name == OutboundRulesPermissions.ViewOutboundDecisions.Name);
        var names = OutboundRulesKit.CreateNames();

        return new OutboundRulesReportDataSource(
            new OutboundDecisionsReportDataSet(
                session,
                authorization,
                names,
                new OutboundDecisionDescriber(Mock.Of<ILocalClock>(), new PassThroughStringLocalizer<OutboundDecisionDescriber>()),
                new PassThroughStringLocalizer<OutboundDecisionsReportDataSet>()),
            new OutboundOverridesReportDataSet(session, authorization, names, new PassThroughStringLocalizer<OutboundOverridesReportDataSet>()));
    }

    private static DataSourceQuery Query(string dataSet)
        => new()
        {
            DataSet = dataSet,
            MaxRows = 100,
            Context = new DataSourceContext { User = _user },
        };

    private static object[] Column(DataRowSet table, string name)
    {
        var index = table.Fields.ToList().FindIndex(field => field.Name == name);

        return [.. table.Rows.Select(row => row[index])];
    }
}
