using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// A chat keeps its connection, and with it the user, from when the page was opened. An account that was disabled or lost
/// a role since is refused at the next turn, tool and approved call.
/// </summary>
public sealed class AIUserSignInCheckTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ai-sign-in-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new UserIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        var schema = new SchemaBuilder(_store.Configuration, transaction);
        await schema.CreateMapIndexTableAsync<UserIndex>(table => table
            .Column<string>(nameof(UserIndex.NormalizedUserName))
            .Column<string>(nameof(UserIndex.NormalizedEmail))
            .Column<bool>(nameof(UserIndex.IsEnabled))
            .Column<bool>(nameof(UserIndex.IsLockoutEnabled))
            .Column<DateTime?>(nameof(UserIndex.LockoutEndUtc))
            .Column<int>(nameof(UserIndex.AccessFailedCount))
            .Column<string>(nameof(UserIndex.UserId)));
        await session.SaveAsync(new User { UserId = "user-1", UserName = "ana", NormalizedUserName = "ANA", IsEnabled = true, SecurityStamp = "stamp-1" }, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        _store?.Dispose();
        File.Delete(_databasePath);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("nothing", true)]
    [InlineData("role removed", false)]
    [InlineData("disabled", false)]
    [InlineData("deleted", false)]
    public async Task AChangeToTheAccount_EndsTheSignIn(string change, bool current)
    {
        // Arrange
        var check = Check();
        var principal = SignedIn("stamp-1");
        Assert.True(await check.IsCurrentAsync(principal, TestContext.Current.CancellationToken));

        // Act
        await ChangeAsync(change);

        // Assert: the same check, as in a turn that waited for an approval.
        Assert.Equal(current, await check.IsCurrentAsync(principal, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AVisitorAKeyAndAToken_HaveNoSignInToCheck()
    {
        // Arrange
        var token = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-9")], "Bearer"));

        // Assert
        Assert.True(await Check().IsCurrentAsync(null, TestContext.Current.CancellationToken));
        Assert.True(await Check().IsCurrentAsync(new ClaimsPrincipal(new ClaimsIdentity()), TestContext.Current.CancellationToken));
        Assert.True(await Check().IsCurrentAsync(token, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASignInWithoutAStamp_StandsWhileTheAccountIsEnabled()
    {
        Assert.True(await Check().IsCurrentAsync(SignedIn(stamp: null), TestContext.Current.CancellationToken));

        await ChangeAsync("disabled");

        Assert.False(await Check().IsCurrentAsync(SignedIn(stamp: null), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheGate_OffersNothing_AndRefusesACallThatWaited_WhenTheSignInEnded()
    {
        // Arrange: the turn starts while the account is fine, and a call waits for an approval.
        var services = AgentToolTestContext.CreateServices();
        services.AddSingleton<IAIUserSignInCheck>(Check());
        services.AddCoreAITool<FakeTool>("open").WithTitle("Open").WithDescription("Open").AsRead().AnonymousSafe();
        await using var provider = services.BuildServiceProvider();
        var subject = AIToolAccessSubject.ForDefinition(provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools["open"]);
        var caller = AIToolCaller.FromPrincipal(SignedIn("stamp-1"));
        var arguments = new AIFunctionArguments { Services = provider };
        var turn = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);
        Assert.True(await turn.CanOfferAsync(subject, caller, TestContext.Current.CancellationToken));
        Assert.True((await turn.CanCallAsync(subject, caller, arguments, TestContext.Current.CancellationToken)).IsAllowed);

        // Act
        await ChangeAsync("role removed");
        var decision = await turn.CanCallAsync(subject, caller, arguments, TestContext.Current.CancellationToken);
        var nextTurn = await new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance).CanOfferAsync(subject, caller, TestContext.Current.CancellationToken);
        var visitor = await new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance).CanOfferAsync(subject, AIToolCaller.FromPrincipal(new ClaimsPrincipal(new ClaimsIdentity())), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("sign in again", decision.Reason, StringComparison.Ordinal);
        Assert.False(nextTurn);
        Assert.True(visitor);
    }

    private AIUserSignInCheck Check()
        => new(_store, Options.Create(new IdentityOptions { ClaimsIdentity = { UserIdClaimType = ClaimTypes.NameIdentifier } }));

    private static ClaimsPrincipal SignedIn(string stamp)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "ana")], IdentityConstants.ApplicationScheme);

        if (stamp is not null)
        {
            identity.AddClaim(new Claim(new ClaimsIdentityOptions().SecurityStampClaimType, stamp));
        }

        return new ClaimsPrincipal(identity);
    }

    private async Task ChangeAsync(string change)
    {
        await using var session = _store.CreateSession();
        var user = await session.Query<User, UserIndex>(index => index.UserId == "user-1").FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        switch (change)
        {
            case "role removed":
                // Orchard Core writes a new stamp when a role is removed.
                user.SecurityStamp = "stamp-2";
                break;
            case "disabled":
                user.IsEnabled = false;
                break;
            case "deleted":
                session.Delete(user);
                break;
        }

        if (change != "deleted")
        {
            await session.SaveAsync(user, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class FakeTool : AIFunction
    {
        public override string Name => "open";

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>("done");
    }
}
