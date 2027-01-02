using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Tests the list of the rules, and how a lawyer's review of them is written down.
/// </summary>
public sealed partial class OutboundRuleReviewsTests
{
    private static readonly DateTime _nowUtc = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc).AddTicks(1_234_567);

    private readonly SiteSettings _site = new();

    [Fact]
    public async Task TheCatalog_ListsEveryRule_WithTheCountriesFirst_AndThePlacesWithoutRulesOfTheirOwn()
    {
        // Act
        var rules = await CreateCatalog("site").GetRulesAsync();

        // Assert
        Assert.Equal(OutboundRulesKit.RuleSet.Definitions.Count, rules.Count(rule => rule.Definition is not null));
        Assert.Equal(OutboundRulesKit.RuleSet.Jurisdictions.Count(place => place.Coverage == OutboundJurisdictionCoverage.CountryOnly), rules.Count(rule => rule.Definition is null));
        Assert.All(rules, rule => Assert.Equal(OutboundReviewStatus.Unreviewed, rule.Status));
        Assert.DoesNotContain('-', rules[0].Place.Code);
        Assert.Equal(rules.Count, rules.Select(rule => rule.Id).Distinct().Count());
    }

    [Fact]
    public async Task AReview_CoversEveryRuleOfItsPlaces_AndRunsOut()
    {
        // Arrange
        var nowUtc = _nowUtc;
        var reviews = CreateReviews("site", () => nowUtc);

        // Act
        var count = await reviews.ConfirmAsync(User(), Statement("US-FL", "US-WY"));
        var rules = await CreateCatalog("site", () => nowUtc).GetRulesAsync();
        nowUtc = new DateTime(2027, 12, 2, 0, 0, 0, DateTimeKind.Utc);
        var later = await CreateCatalog("site", () => nowUtc).GetRulesAsync();

        // Assert
        Assert.Equal(rules.Count(rule => rule.Place.Code is "US-FL" or "US-WY"), count);
        Assert.All(rules, rule => Assert.Equal(rule.Place.Code is "US-FL" or "US-WY" ? OutboundReviewStatus.Reviewed : OutboundReviewStatus.Unreviewed, rule.Status));
        Assert.All(rules.Where(rule => rule.Place.Code == "US-FL"), rule => Assert.Equal(("J. Doe, Doe Law", "Dana", new DateOnly(2027, 12, 1)), (rule.Confirmation.Reviewer, rule.Confirmation.UserName, rule.ReviewDue)));
        Assert.All(later.Where(rule => rule.Place.Code == "US-FL"), rule => Assert.Equal(OutboundReviewStatus.Expired, rule.Status));
    }

    [Theory]
    [InlineData("", "File 12", "2027-12-01", true)]
    [InlineData("J. Doe", " ", "2027-12-01", true)]
    [InlineData("J. Doe", "File 12", "2027-01-02", true)]
    [InlineData("J. Doe", "File 12", "2029-01-03", true)]
    [InlineData("J. Doe", "File 12", "2027-12-01", false)]
    public async Task AReview_ThatIsIncomplete_TooLong_OrNotAllowed_CountsForNothing(string reviewer, string reference, string due, bool mayManage)
    {
        // Arrange
        var statement = Statement("US-FL");
        statement.Reviewer = reviewer;
        statement.Reference = reference;
        statement.ReviewDue = DateOnly.Parse(due, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var count = await CreateReviews("site", () => _nowUtc, mayManage).ConfirmAsync(User(), statement);

        // Assert
        Assert.Equal(0, count);
        Assert.All(await CreateCatalog("site").GetRulesAsync(), rule => Assert.Equal(OutboundReviewStatus.Unreviewed, rule.Status));
    }

    [Fact]
    public async Task AReview_FromAnotherSite_OrWithAChangedDate_DoesNotCount()
    {
        // Arrange: what an import or a hand on the database brings along.
        await CreateReviews("other-site", () => _nowUtc).ConfirmAsync(User(), Statement("US-FL"));

        // Act
        var imported = await CreateCatalog("site").GetRulesAsync();
        _site.Alter<OutboundRuleConfirmations>(stored =>
        {
            foreach (var item in stored.Items)
            {
                item.ReviewDue = item.ReviewDue.AddYears(50);
            }
        });
        var changed = await CreateCatalog("other-site").GetRulesAsync();

        // Assert
        Assert.All(imported, rule => Assert.Equal(OutboundReviewStatus.Unreviewed, rule.Status));
        Assert.All(changed, rule => Assert.Equal(OutboundReviewStatus.Unreviewed, rule.Status));
    }

    private OutboundRuleCatalog CreateCatalog(string key, Func<DateTime> now = null)
        => new(new EmbeddedOutboundRuleSetProvider(), CreateStore(key), Clock(now ?? (() => _nowUtc)), Options.Create(new OutboundRulesOptions()));

    private OutboundRuleReviews CreateReviews(string key, Func<DateTime> now, bool mayManage = true)
        => new(CreateCatalog(key, now), CreateStore(key), new FakeAuthorizationService((permission, _) => mayManage && permission == OutboundRulesPermissions.ManageOutboundRules), Clock(now));

    private OutboundRuleConfirmationStore CreateStore(string key)
    {
        var hasher = new Mock<IKeyedHasher>();
        hasher.Setup(item => item.Hash(It.IsAny<string>(), It.IsAny<string>())).Returns((string purpose, string value) => $"{key}|{purpose}|{value}");

        // An entity keeps the object it read first, so each reader gets the stored text as an entity of its own. The store
        // keeps times to the second.
        var settings = new Mock<ISiteService>();
        settings.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(_site);
        settings.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(() => new SiteSettings { Properties = JsonNode.Parse(SecondFractions().Replace(_site.Properties.ToJsonString(), "$1")).AsObject() });

        return new OutboundRuleConfirmationStore(settings.Object, hasher.Object);
    }

    private static IClock Clock(Func<DateTime> now)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(now);

        return clock.Object;
    }

    private static OutboundReviewStatement Statement(params string[] places)
        => new()
        {
            Places = places,
            Reviewer = "J. Doe, Doe Law",
            Reference = "File 12",
            ReviewDue = new DateOnly(2027, 12, 1),
        };

    private static ClaimsPrincipal User()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "Dana")], "Identity.Application"));

    [GeneratedRegex(@"(T\d\d:\d\d:\d\d)\.\d+")]
    private static partial Regex SecondFractions();
}
