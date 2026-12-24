using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B;

/// <summary>
/// The account editor's Business buying rules, which moved from <c>B2BAccountPartDisplayDriver</c> into
/// <see cref="B2BAccountSettingsRules"/>. These pin what the card did before the move: the ranges of the terms, the order
/// limits it keeps, who may be the punchout buyer, the values it saves and when it makes a punchout key.
/// </summary>
public sealed class B2BAccountSettingsRulesTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>
    /// Terms within their ranges have no problem; no terms and no limits are fine too.
    /// </summary>
    [Theory]
    [InlineData(null, 0.0, null, null)]
    [InlineData(0, 0.0, 0.0, 0.0)]
    [InlineData(365, 100.0, 5000.0, 1000.0)]
    public void CheckTerms_WhenTheTermsAreInRange_ReturnsNoProblem(int? netDays, double depositPercent, double? creditLimit, double? monthlyBudget)
    {
        // Act
        var problems = B2BAccountSettingsRules.CheckTerms(netDays, (decimal)depositPercent, (decimal?)creditLimit, (decimal?)monthlyBudget);

        // Assert
        Assert.Empty(problems);
    }

    /// <summary>
    /// Net days out of 0 to 365, a deposit out of 0 to 100 percent and a negative credit limit or budget are each a
    /// problem, which the card shows on the net days, deposit and credit limit fields.
    /// </summary>
    [Fact]
    public void CheckTerms_WhenEveryTermIsOutOfRange_ReturnsEachProblem()
    {
        // Act
        var problems = B2BAccountSettingsRules.CheckTerms(366, 100.01m, null, -1m);

        // Assert
        Assert.Equal(
            [B2BAccountSettingsProblem.NetDaysOutOfRange, B2BAccountSettingsProblem.DepositOutOfRange, B2BAccountSettingsProblem.NegativeAmount],
            problems);
    }

    /// <summary>
    /// A negative credit limit and a negative budget are one problem, as the card showed one error for both.
    /// </summary>
    [Fact]
    public void CheckTerms_WhenTheCreditLimitAndTheBudgetAreNegative_ReturnsOneProblem()
    {
        // Act
        var problems = B2BAccountSettingsRules.CheckTerms(-1, -1m, -5m, -5m);

        // Assert
        Assert.Equal(
            [B2BAccountSettingsProblem.NetDaysOutOfRange, B2BAccountSettingsProblem.DepositOutOfRange, B2BAccountSettingsProblem.NegativeAmount],
            problems);
    }

    /// <summary>
    /// The card keeps one limit for each buyer, the first given, and only a limit above zero for a named buyer.
    /// </summary>
    [Fact]
    public void CleanOrderLimits_KeepsTheFirstPositiveLimitOfEachBuyer()
    {
        // Act
        var limits = B2BAccountSettingsRules.CleanOrderLimits(
        [
            ("ana", 500m),
            ("", 100m),
            (null, 100m),
            ("ben", 0m),
            ("cid", null),
            ("ana", 900m),
            ("dee", 250m),
        ]);

        // Assert
        Assert.Equal([("ana", 500m), ("dee", 250m)], limits.Select(limit => (limit.UserId, limit.Limit)));
    }

    /// <summary>
    /// No rows keep no limits.
    /// </summary>
    [Fact]
    public void CleanOrderLimits_WhenThereAreNoRows_KeepsNone()
    {
        // Act
        var limits = B2BAccountSettingsRules.CleanOrderLimits(null);

        // Assert
        Assert.Empty(limits);
    }

    /// <summary>
    /// The punchout buyer must be one of the account's members: no user, an unknown user and a user who is not a member
    /// are all refused with the same problem.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("ghost")]
    [InlineData("outsider")]
    public async Task CheckPunchoutUserAsync_WhenTheUserIsNotAMember_RefusesThem(string userId)
    {
        // Arrange
        var users = Users();

        // Act
        var problem = await B2BAccountSettingsRules.CheckPunchoutUserAsync(userId, Members(), users.Object);

        // Assert
        Assert.Equal(B2BAccountSettingsProblem.PunchoutUserNotMember, problem);
    }

    /// <summary>
    /// A member who is a site administrator can't be the punchout buyer.
    /// </summary>
    [Fact]
    public async Task CheckPunchoutUserAsync_WhenTheMemberIsAnAdministrator_RefusesThem()
    {
        // Arrange
        var users = Users();

        // Act
        var problem = await B2BAccountSettingsRules.CheckPunchoutUserAsync("admin", Members(), users.Object);

        // Assert
        Assert.Equal(B2BAccountSettingsProblem.PunchoutUserIsAdministrator, problem);
        users.Verify(manager => manager.IsInRoleAsync(It.IsAny<IUser>(), "Administrator"), Times.Once);
    }

    /// <summary>
    /// A member who only buys may be the punchout buyer.
    /// </summary>
    [Fact]
    public async Task CheckPunchoutUserAsync_WhenTheMemberOnlyBuys_AcceptsThem()
    {
        // Arrange
        var users = Users();

        // Act
        var problem = await B2BAccountSettingsRules.CheckPunchoutUserAsync("buyer", Members(), users.Object);

        // Assert
        Assert.Null(problem);
    }

    /// <summary>
    /// The settings are saved as the card saved them: blank texts and a blank price list are none, the rest as given.
    /// </summary>
    [Fact]
    public void ApplySettings_SavesTheValuesTidied()
    {
        // Arrange
        var part = new B2BAccountPart { TaxId = "OLD", PriceListId = "old" };
        var limits = new List<BuyerOrderLimit> { new() { UserId = "ana", Limit = 500m } };

        // Act
        B2BAccountSettingsRules.ApplySettings(part, new B2BAccountSettings
        {
            Enabled = true,
            TaxId = "  ",
            BillingEmail = "  billing@example.com ",
            NetDays = 30,
            DepositPercent = 25m,
            CreditLimit = 10000m,
            RequirePurchaseOrder = true,
            MonthlyBudget = 2000m,
            PriceListId = " ",
            OrderLimits = limits,
        });

        // Assert
        Assert.True(part.Enabled);
        Assert.Null(part.TaxId);
        Assert.Equal("billing@example.com", part.BillingEmail);
        Assert.Equal(30, part.Terms.NetDays);
        Assert.Equal(25m, part.Terms.DepositPercent);
        Assert.Equal(10000m, part.Terms.CreditLimit);
        Assert.True(part.Terms.RequirePurchaseOrder);
        Assert.Equal(2000m, part.MonthlyBudget);
        Assert.Null(part.PriceListId);
        Assert.Same(limits, part.OrderLimits);
    }

    /// <summary>
    /// Turning punchout on or off sets its buyer and keeps the key the account already has.
    /// </summary>
    [Fact]
    public void ApplyPunchout_SetsTheBuyerAndKeepsTheKey()
    {
        // Arrange
        var part = new B2BAccountPart { Punchout = new AccountPunchout { Enabled = true, UserId = "buyer", KeyHash = "HASH", KeyCreatedUtc = _now } };
        var fresh = new B2BAccountPart();

        // Act
        B2BAccountSettingsRules.ApplyPunchout(part, false, null);
        B2BAccountSettingsRules.ApplyPunchout(fresh, true, "buyer");

        // Assert
        Assert.False(part.Punchout.Enabled);
        Assert.Null(part.Punchout.UserId);
        Assert.Equal("HASH", part.Punchout.KeyHash);
        Assert.True(fresh.Punchout.Enabled);
        Assert.Equal("buyer", fresh.Punchout.UserId);
    }

    /// <summary>
    /// With punchout on, a key is made the first time and whenever a new one is asked for; the account keeps only its
    /// hash, and the key is shown once.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("HASH", true)]
    public void IssuePunchoutKey_WhenPunchoutIsOnAndAKeyIsNeeded_MakesOne(string keyHash, bool asked)
    {
        // Arrange
        var part = new B2BAccountPart { Punchout = new AccountPunchout { Enabled = true, KeyHash = keyHash } };

        // Act
        var key = B2BAccountSettingsRules.IssuePunchoutKey(part, asked, _now);

        // Assert
        Assert.False(string.IsNullOrEmpty(key));
        Assert.Equal(PunchoutService.Hash(key), part.Punchout.KeyHash);
        Assert.Equal(_now, part.Punchout.KeyCreatedUtc);
    }

    /// <summary>
    /// No key is made when punchout is off, even when asked for, nor when the account has one and no new one is asked
    /// for.
    /// </summary>
    [Theory]
    [InlineData(false, null, true)]
    [InlineData(true, "HASH", false)]
    public void IssuePunchoutKey_WhenNoKeyIsNeeded_MakesNone(bool enabled, string keyHash, bool asked)
    {
        // Arrange
        var part = new B2BAccountPart { Punchout = new AccountPunchout { Enabled = enabled, KeyHash = keyHash } };

        // Act
        var key = B2BAccountSettingsRules.IssuePunchoutKey(part, asked, _now);

        // Assert
        Assert.Null(key);
        Assert.Equal(keyHash, part.Punchout.KeyHash);
        Assert.Null(part.Punchout.KeyCreatedUtc);
    }

    private static AccountMembersPart Members()
        => new()
        {
            Members =
            [
                new AccountMember { UserId = "buyer", UserName = "buyer" },
                new AccountMember { UserId = "admin", UserName = "admin" },
            ],
        };

    private static Mock<UserManager<IUser>> Users()
    {
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        foreach (var name in new[] { "buyer", "admin", "outsider" })
        {
            var user = Mock.Of<IUser>(value => value.UserName == name);

            users.Setup(manager => manager.FindByIdAsync(name)).ReturnsAsync(user);
            users.Setup(manager => manager.IsInRoleAsync(user, "Administrator")).ReturnsAsync(name == "admin");
        }

        return users;
    }
}
