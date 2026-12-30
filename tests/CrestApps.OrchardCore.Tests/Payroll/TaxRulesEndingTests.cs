using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Income tax rules that end with nothing after them: who is told, when, once, and which shipped recipe they are
/// pointed to. The setup's employer is registered in US, and its one rule (US-SS) is made to end on 31 December 2026.
/// </summary>
public sealed class TaxRulesEndingTests
{
    private static readonly DateOnly _lastDay = new(2026, 12, 31);

    [Fact]
    public async Task ANotice_IsSentOnceFrom45DaysBefore_AndTheBannerGoesWhenALaterVersionIsAdded()
    {
        var site = new Site();
        await using var harness = await site.CreateAsync();

        // 46 days before the last day: nothing.
        site.Today = _lastDay.AddDays(-46);
        Assert.Empty(await ListAsync(harness));
        Assert.Equal(0, await NotifyAsync(harness));

        // 45 days before: one notice, and the banner.
        site.Today = _lastDay.AddDays(-45);
        Assert.Equal(1, await NotifyAsync(harness));

        var ending = Assert.Single(await ListAsync(harness));

        Assert.Equal(("US-SS", "US", _lastDay), (ending.TaxCode, ending.Jurisdiction, ending.LastDay));

        // The next day: no second notice, and still the banner.
        site.Today = _lastDay.AddDays(-44);
        Assert.Equal(0, await NotifyAsync(harness));
        Assert.Single(await ListAsync(harness));

        var message = Assert.Single(site.Sent);

        Assert.Equal((TaxationConstants.TaxRulesEndingNotificationType, "~/Admin/taxation/income-tax-rules"), (message.Type, message.Url));
        Assert.Contains("US-SS", message.Summary, StringComparison.Ordinal);

        // A version that starts the day after: nothing ends. One that leaves a day out doesn't help.
        await AddVersionAsync(harness, _lastDay.AddDays(2));
        Assert.Single(await ListAsync(harness));

        await AddVersionAsync(harness, _lastDay.AddDays(1));
        Assert.Empty(await ListAsync(harness));
    }

    [Fact]
    public async Task ARuleThatEndedAlready_IsStillListed_AndOneThatEndsForGoodIsNot()
    {
        var site = new Site { Today = _lastDay.AddDays(20) };
        await using var harness = await site.CreateAsync();

        Assert.Single(await ListAsync(harness));

        await ChangeRuleAsync(harness, rule => rule.EndsForGood = true);

        Assert.Empty(await ListAsync(harness));
    }

    [Theory]
    [InlineData("US", null, EmployerStatus.Active, true)]
    [InlineData("US", "Unemployment", EmployerStatus.Active, false)]
    [InlineData("US-MI", null, EmployerStatus.Active, false)]
    [InlineData("US", null, EmployerStatus.Inactive, false)]
    public async Task OnlyRulesAnActiveEmployerIsRegisteredFor_AreListed(string jurisdiction, string category, EmployerStatus status, bool listed)
    {
        var site = new Site { Today = _lastDay };
        await using var harness = await site.CreateAsync(employer =>
        {
            employer.Status = status;
            employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = jurisdiction, Categories = category is null ? [] : [category] }];
        });

        Assert.Equal(listed, (await ListAsync(harness)).Count == 1);
    }

    [Fact]
    public async Task ATaxCalculatedElsewhereAfterTheLastDay_IsNotListed()
    {
        var site = new Site { Today = _lastDay };
        await using var harness = await site.CreateAsync(employer => employer.TaxExceptions = [new EmployerTaxException { Jurisdiction = "US", Reason = "Paid by Northwind Payroll", LastDay = new DateOnly(2027, 12, 31) }]);

        Assert.Empty(await ListAsync(harness));
    }

    [Fact]
    public async Task NobodyToTell_IsTriedAgainTheNextDay()
    {
        var site = new Site { Today = _lastDay.AddDays(-10), HasManagers = false };
        await using var harness = await site.CreateAsync();

        Assert.Equal(0, await NotifyAsync(harness));

        site.HasManagers = true;
        site.Today = site.Today.AddDays(1);

        Assert.Equal(1, await NotifyAsync(harness));
    }

    [Fact]
    public async Task TheShippedRecipe_IsFoundByTheTaxAndTheDay_FromTheRecipesThemselves()
    {
        var folder = Path.Combine(ShippedTaxRules.Root(), "src", "Modules", "CrestApps.OrchardCore.Taxation", "Recipes");
        using var files = new PhysicalFileProvider(folder);
        var harvester = new Mock<IRecipeHarvester>();

        harvester.Setup(candidate => candidate.HarvestRecipesAsync()).ReturnsAsync(files.GetDirectoryContents(string.Empty)
            .Where(file => file.Name.EndsWith(".recipe.json", StringComparison.Ordinal))
            .Select(file => new RecipeDescriptor { Name = file.Name, DisplayName = file.Name, Categories = ["taxation"], RecipeFileInfo = file, BasePath = folder })
            .ToList());

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var finder = new IncomeTaxRuleRecipeFinder([harvester.Object], cache, NullLogger<IncomeTaxRuleRecipeFinder>.Instance);

        Assert.Equal("income-tax-united-states-2027.recipe.json", await finder.FindAsync("US-SS-EE", new DateOnly(2027, 1, 1), TestContext.Current.CancellationToken));
        Assert.Equal("income-tax-united-states-2026.recipe.json", await finder.FindAsync("us-ss-ee", new DateOnly(2026, 12, 31), TestContext.Current.CancellationToken));
        Assert.Null(await finder.FindAsync("US-SS-EE", new DateOnly(2031, 1, 1), TestContext.Current.CancellationToken));
        Assert.Null(await finder.FindAsync("XX-NONE", new DateOnly(2027, 1, 1), TestContext.Current.CancellationToken));

        // Read once: the second question came from memory.
        harvester.Verify(candidate => candidate.HarvestRecipesAsync(), Times.Once);
    }

    private static Task<IReadOnlyList<IncomeTaxRuleEnding>> ListAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<IIncomeTaxRulesEndingService>().ListAsync(), commit: false);

    private static Task<int> NotifyAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<IIncomeTaxRulesEndingService>().NotifyAsync());

    private static Task ChangeRuleAsync(CalendarTestHarness harness, Action<IncomeTaxRule> change)
        => harness.RunAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
            var rule = (await rules.ListAsync()).Single();

            change(rule);
            await rules.UpdateAsync(rule);
        });

    private static Task AddVersionAsync(CalendarTestHarness harness, DateOnly from)
        => harness.RunAsync(async services =>
        {
            var rules = services.GetRequiredService<IIncomeTaxRuleManager>();
            var rule = await rules.NewAsync();

            rule.Name = "Social insurance " + from.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            rule.TaxCode = "US-SS";
            rule.Jurisdiction = "US";
            rule.Category = IncomeTaxCategories.SocialInsurance;
            rule.Method = "Percentage";
            rule.Rate = 6.2m;
            rule.EffectiveFrom = from;
            rule.EffectiveTo = from.AddYears(1);
            await rules.CreateAsync(rule);
        });

    private sealed class Site
    {
        public DateOnly Today { get; set; } = _lastDay;

        public bool HasManagers { get; set; } = true;

        public List<NotificationMessage> Sent { get; } = [];

        public async Task<CalendarTestHarness> CreateAsync(Action<Employer> employerSetup = null)
        {
            var notifications = new Mock<INotificationService>();
            var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

            notifications
                .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
                .Callback((object _, INotificationMessage message, CancellationToken _) => Sent.Add((NotificationMessage)message))
                .ReturnsAsync(new NotificationSendResult { SuccessfulCount = 1 });
            users.Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>())).ReturnsAsync(() => HasManagers ? [Mock.Of<IUser>()] : []);
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync("admin");

            var harness = await PayRunTests.CreateHarnessAsync(services =>
            {
                services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => Today.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), TimeSpan.Zero));
                services.AddSingleton(notifications.Object);
                services.AddSingleton(users.Object);
                services.AddSingleton<IDocumentManager<IncomeTaxRulesEndingNotices>>(new InMemoryDocumentManager<IncomeTaxRulesEndingNotices>());
            });

            await PayRunTests.SetUpAsync(harness, employerSetup: employerSetup);
            await ChangeRuleAsync(harness, rule => rule.EffectiveTo = _lastDay);

            return harness;
        }
    }
}
