using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Localization;
using Microsoft.AspNetCore.Authorization;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The account health signals of agreements (WP06-T10): consumption of the most used entitlement this period, and an
/// agreement ending soon without renewing on its own; nothing for a user who can't see agreements.
/// </summary>
public sealed class AgreementHealthSignalTests
{
    [Theory]
    [InlineData(0.5, 100)]
    [InlineData(0.8, 100)]
    [InlineData(1.0, 60)]
    [InlineData(1.3, 0)]
    public void Consumption_IsFullTo80Percent_NoneAt130(double share, int score)
        => Assert.Equal(score, AgreementHealthSignalProvider.ConsumptionScore(share));

    [Fact]
    public async Task Signals_ReadTheMostUsedEntitlement_AndTheNearestEnd()
    {
        // Arrange (an agreement ending in 14 days, its hours at 90%)
        var agreement = new Agreement { ItemId = "a", Number = "SA-00001", AccountId = "contoso", Status = AgreementStatus.Active, StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 11, 30) };
        var balances = new Mock<IAgreementBalanceService>();
        balances.Setup(service => service.ListInForceAsync("contoso", null, It.IsAny<CancellationToken>())).ReturnsAsync([agreement]);
        balances.Setup(service => service.GetEntitlementBalancesAsync(agreement, null, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new EntitlementBalance
            {
                Entitlement = new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600 },
                Current = new EntitlementPeriodBalance { Allowance = 600, Used = 540, FromAllowance = 540, Left = 60 },
            },
        ]);
        var allowed = Mock.Of<IAuthorizationService>();
        Mock.Get(allowed).Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(AuthorizationResult.Success());
        var denied = Mock.Of<IAuthorizationService>();
        Mock.Get(denied).Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(AuthorizationResult.Failed());
        var clock = Mock.Of<IClock>(value => value.UtcNow == AgreementsTests.Noon);

        // Act
        var signals = await new AgreementHealthSignalProvider(balances.Object, allowed, clock, new PassThroughLocalizer<AgreementHealthSignalProvider>())
            .GetSignalsAsync("contoso", new ClaimsPrincipal(new ClaimsIdentity("test")), TestContext.Current.CancellationToken);
        var none = await new AgreementHealthSignalProvider(balances.Object, denied, clock, new PassThroughLocalizer<AgreementHealthSignalProvider>())
            .GetSignalsAsync("contoso", new ClaimsPrincipal(new ClaimsIdentity("test")), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            [(AgreementHealthSignalProvider.ConsumptionKey, 80), (AgreementHealthSignalProvider.RenewalKey, 23)],
            signals.Select(signal => (signal.Key, signal.Score)));
        Assert.Empty(none);
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}