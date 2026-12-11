using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Xapi;
using CrestApps.OrchardCore.Learning.Xapi.AITools;
using CrestApps.OrchardCore.Learning.Xapi.Core;
using CrestApps.OrchardCore.Learning.Xapi.Services;
using CrestApps.OrchardCore.Tests.Learning.Xapi;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Grading;

/// <summary>
/// The learning statement tools read the record store as the Learning statements page does, with Read all learning
/// statements: filters by actor, verb and day in the user's time zone, the actor named by the site user, and one
/// statement's JSON.
/// </summary>
public sealed class LearningStatementToolsTests
{
    private static readonly string _readAll = LearningXapiPermissions.ReadAllLearningStatements.Name;

    [Fact]
    public async Task ListAndGetLearningStatements_FilterAndReadStatements_OnlyWithReadAllLearningStatements()
    {
        // Arrange
        await using var lrs = await XapiTestHarness.CreateAsync(services =>
        {
            AddToolServices(services).Set("user-1", "Learner One", "one@contoso.com");
            services.RemoveAll<LearnerUserLookup>();
            services.AddScoped<LearnerUserLookup>(provider => new SiteUsers(provider.GetRequiredService<IUserSearchService>()));
            services.AddScoped<XapiStatementBrowser>();
        });
        var mailbox = XapiSamples.Simple(XapiSamples.NewId());
        var account = XapiSamples.Simple(XapiSamples.NewId(), verb: XapiSamples.Attempted, activity: XapiSamples.Course);
        account["actor"] = XapiAgents.Account("https://site.example.com", "user-1", "Learner One");
        await lrs.PostAsync(mailbox);
        lrs.Clock.UtcNow = lrs.Clock.UtcNow.AddDays(2);
        await lrs.PostAsync(account);
        var reader = User("auditor", _readAll);
        var accountId = account["id"].GetValue<string>();

        // Act
        var all = Parse(await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), reader));
        var byUser = Parse(await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), reader, new() { ["actor"] = "user-1" }));
        var byVerb = Parse(await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), reader, new() { ["verb"] = XapiSamples.Attempted }));
        var firstDay = Parse(await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), reader, new() { ["to"] = "2026-11-02" }));
        var badRegistration = Parse(await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), reader, new() { ["registration"] = "not-a-uuid" }));
        var one = Parse(await InvokeAsync(lrs.Inner, new GetLearningStatementTool(), reader, new() { ["statementId"] = accountId }));
        var missing = await InvokeAsync(lrs.Inner, new GetLearningStatementTool(), reader, new() { ["statementId"] = XapiSamples.NewId() });
        var lacking = await InvokeAsync(lrs.Inner, new ListLearningStatementsTool(), User("eve", LearningXapiPermissions.ReadOwnLearningStatements.Name));
        var anonymous = await InvokeAsync(lrs.Inner, new GetLearningStatementTool(), Anonymous, new() { ["statementId"] = accountId });

        // Assert
        Assert.Equal(2, all.GetProperty("total").GetInt32());
        Assert.Equal(accountId, all.GetProperty("statements")[0].GetProperty("id").GetString());
        Assert.Equal("Learner One", Assert.Single(byUser.GetProperty("statements").EnumerateArray()).GetProperty("actor").GetString());
        Assert.Equal(accountId, Assert.Single(byVerb.GetProperty("statements").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(mailbox["id"].GetValue<string>(), Assert.Single(firstDay.GetProperty("statements").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(0, badRegistration.GetProperty("total").GetInt32());
        Assert.Equal("2026-11-04 07:00", one.GetProperty("statement").GetProperty("stored").GetString());
        Assert.Contains(XapiSamples.Course, one.GetProperty("json").GetString(), StringComparison.Ordinal);
        Assert.False(one.GetProperty("jsonTruncated").GetBoolean());
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(missing), StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.Denied(LearningXapiPermissions.ReadAllLearningStatements), lacking);
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
    }

    // The site's users by id, without an Identity store: an account named by a user id is that user.
    private sealed class SiteUsers : LearnerUserLookup
    {
        private readonly IUserSearchService _users;

        public SiteUsers(IUserSearchService users)
            : base(users, null)
        {
            _users = users;
        }

        public override async Task<IDictionary<string, string>> GetUserNamesAsync(IEnumerable<string> userIds)
            => (await _users.GetAsync(userIds)).ToDictionary(user => user.UserId, user => user.DisplayName, StringComparer.Ordinal);

        public override async Task<string> FindUserIdAsync(string userName)
            => (await _users.GetAsync([userName])) is { Count: > 0 } found ? found[0].UserId : null;
    }
}
