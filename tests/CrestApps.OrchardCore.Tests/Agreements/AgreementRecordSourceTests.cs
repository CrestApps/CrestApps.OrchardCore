using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Agreements as a record kind: the shared record picker finds agreements by number or name, only within the accounts
/// the user may see, and names them by number and name.
/// </summary>
public sealed class AgreementRecordSourceTests
{
    [Fact]
    public async Task Search_FindsByNumberOrName_WithinTheUsersAccounts()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        await harness.RunAsync(async services =>
        {
            var everything = Source(services, AccountScope.Everything);
            var mine = Source(services, AccountScope.Of(["account-a"]));
            var none = Source(services, null);
            var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

            // Act
            var all = await everything.SearchAsync(new RecordSearch { User = user, Count = 10 }, TestContext.Current.CancellationToken);
            var byName = await everything.SearchAsync(new RecordSearch { User = user, Text = "Support", Count = 10 }, TestContext.Current.CancellationToken);
            var byNumber = await everything.SearchAsync(new RecordSearch { User = user, Text = "00002", Count = 10 }, TestContext.Current.CancellationToken);
            var scoped = await mine.SearchAsync(new RecordSearch { User = user, Count = 10 }, TestContext.Current.CancellationToken);
            var nothing = await none.SearchAsync(new RecordSearch { User = user, Count = 10 }, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["a2", "a1"], all.Select(summary => summary.Id));
            Assert.Equal("SA-00001 Support Hours", Assert.Single(byName).Title);
            Assert.Equal("a2", Assert.Single(byNumber).Id);
            Assert.Equal("a1", Assert.Single(scoped).Id);
            Assert.Empty(nothing);
            Assert.False(await none.CanSearchAsync(user, TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task Summaries_AndViewing_NameTheAgreementAndHonorTheScope()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        await harness.RunAsync(async services =>
        {
            var mine = Source(services, AccountScope.Of(["account-a"]));
            var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

            // Act
            var summaries = await mine.GetSummariesAsync(["a1", "missing"], TestContext.Current.CancellationToken);
            var canViewMine = await mine.CanViewAsync(user, "a1", TestContext.Current.CancellationToken);
            var canViewTheirs = await mine.CanViewAsync(user, "a2", TestContext.Current.CancellationToken);

            // Assert
            var summary = Assert.Single(summaries).Value;
            Assert.Equal("SA-00001 Support Hours", summary.Title);
            Assert.Equal("~/Admin/agreements/edit/a1", summary.AdminUrl);
            Assert.Equal(AgreementsConstants.RecordKind, mine.Kind);
            Assert.True(canViewMine);
            Assert.False(canViewTheirs);
        });
    }

    private static AgreementRecordSource Source(IServiceProvider services, AccountScope scope)
    {
        var access = new Mock<IAgreementAccessService>();
        access.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(scope);

        return new AgreementRecordSource(
            services.GetRequiredService<ISession>(),
            new AgreementStore(services.GetRequiredService<ISession>()),
            access.Object,
            Options.Create(new AdminOptions()));
    }

    private static async Task<CalendarTestHarness> CreateHarnessAsync()
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services => services.AddAgreementsCore(),
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider()],
            [AgreementsConstants.CollectionName]);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            await store.CreateAsync(new Agreement { ItemId = "a1", Number = "SA-00001", Name = "Support Hours", AccountId = "account-a", Status = AgreementStatus.Active, StartDate = new DateOnly(2026, 1, 1) }, TestContext.Current.CancellationToken);
            await store.CreateAsync(new Agreement { ItemId = "a2", Number = "SA-00002", Name = "Retainer", AccountId = "account-b", Status = AgreementStatus.Active, StartDate = new DateOnly(2026, 1, 1) }, TestContext.Current.CancellationToken);
        });

        return harness;
    }
}
