using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Invoicing;

public sealed class EstimateAmountTextTests
{
    // The totals of an estimate hold its one-time lines only.
    public static TheoryData<decimal, EstimateRecurringTotal[], string> Offers()
        => new()
        {
            { 500m, [], "USD 500.00" },
            { 0m, [], "USD 0.00" },
            { 0m, [Each(EstimateRecurringFrequency.Month, 995.45m)], "USD 995.45 each month" },
            { 500m, [Each(EstimateRecurringFrequency.Month, 995.45m)], "USD 500.00 once, USD 995.45 each month" },
            { 0m, [Each(EstimateRecurringFrequency.Quarter, 300m)], "USD 300.00 each quarter" },
            { 0m, [Each(EstimateRecurringFrequency.Month, 750m), Each(EstimateRecurringFrequency.Year, 1200m)], "USD 750.00 each month, USD 1200.00 each year" },
        };

    [Theory]
    [MemberData(nameof(Offers))]
    public async Task TheEmailOfAnEstimate_SaysWhatIsPaidOnceAndWhatIsPaidEachPeriod(decimal oneTime, EstimateRecurringTotal[] recurring, string expected)
    {
        // Arrange
        var estimate = new Estimate
        {
            ItemId = "e1",
            Number = "EST-1",
            Currency = "USD",
            Status = EstimateStatus.Sent,
            RecipientEmail = "pat@example.com",
            Totals = new DocumentTotals { Total = oneTime },
            RecurringTotals = [.. recurring],
        };
        var store = new Mock<IEstimateStore>();
        store.Setup(estimates => estimates.FindByIdAsync("e1", It.IsAny<CancellationToken>())).ReturnsAsync(estimate);
        CommerceEmailContent content = null;
        var email = new Mock<ICommerceEmailSender>();
        email.Setup(sender => sender.CanSend).Returns(true);
        email.Setup(sender => sender.SendWithResultAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (CommerceEmail _, Func<CancellationToken, Task<CommerceEmailContent>> build, CancellationToken cancellationToken) =>
            {
                content = await build(cancellationToken);

                return CommerceEmailResult.Success();
            });
        var pdf = new Mock<IInvoicePdfService>();
        pdf.Setup(service => service.GetAsync(It.IsAny<Estimate>(), It.IsAny<CancellationToken>())).ReturnsAsync(new InvoicePdf("EST-1.pdf", [1]));
        var site = new Mock<ISiteService>();
        site.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(Mock.Of<ISite>(settings => settings.Properties == new JsonObject()));
        var clock = new TestClock(new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc));
        var links = new EstimateShareLinkService(SignedLinkDoubles.Tokens(clock: clock), SignedLinkDoubles.Urls(site.Object, Mock.Of<LinkGenerator>()), site.Object);
        var sender = new EstimateSender(
            store.Object,
            Mock.Of<IEstimateCommandService>(),
            pdf.Object,
            links,
            new EstimateAmountText(new PassThroughStringLocalizer<EstimateAmountText>()),
            email.Object,
            Mock.Of<ISession>(),
            clock,
            new HttpContextAccessor(),
            NullLogger<EstimateSender>.Instance,
            new PassThroughStringLocalizer<EstimateSender>());

        // Act
        var sent = await sender.SendAsync("e1", to: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Contains($"Estimate EST-1 for {expected} is attached.", content.Text, StringComparison.Ordinal);
        Assert.Equal(expected, content.Values[InvoicingConstants.EmailKinds.TotalValueName]);
    }

    private static EstimateRecurringTotal Each(EstimateRecurringFrequency frequency, decimal total)
        => new() { Frequency = frequency, Total = total };
}
