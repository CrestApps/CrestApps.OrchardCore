using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.WorkOrders.Core.Services;
using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.Tests.WorkOrders;

/// <summary>
/// What a customer signs says each visit of an agreement and its price; what the words leave out is stated as the rule.
/// </summary>
public sealed class WorkOrderAgreementPartDescriberTests
{
    [Theory]
    [InlineData("FREQ=DAILY", "Boiler: a visit every day")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2", "Boiler: a visit every 2 weeks")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TH", "Boiler: a visit every week on Monday, Thursday")]
    [InlineData("FREQ=MONTHLY;COUNT=4", "Boiler: a visit every month, 4 times")]
    [InlineData("FREQ=MONTHLY;BYDAY=2SU", "Boiler: a visit every month (rule FREQ=MONTHLY;BYDAY=2SU)")]
    [InlineData("FREQ=YEARLY", "Boiler: a visit every year")]
    [InlineData("nonsense", "Boiler: visits by the rule nonsense")]
    public async Task ASchedule_IsSaidInWords(string rule, string expected)
    {
        // Arrange
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            // Act
            var lines = await DescribeAsync(new WorkOrderAgreementTerms { Schedules = [new AgreementSchedule { Name = "Boiler", Rule = rule }] });

            // Assert
            Assert.Equal([expected, "The visits are included in the price"], lines);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task APricePerVisit_IsSaid_AlsoWithoutASchedule()
    {
        // Act
        var lines = await DescribeAsync(new WorkOrderAgreementTerms { Pricing = AgreementPricing.PerVisit, PricePerVisit = 95m });

        // Assert
        var line = Assert.Single(lines);
        Assert.StartsWith("Each visit is invoiced at", line, StringComparison.Ordinal);
        Assert.EndsWith(", and tax is added where it applies", line, StringComparison.Ordinal);
        Assert.Contains("95", line, StringComparison.Ordinal);
        Assert.Contains("USD", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutVisits_NothingIsSaid()
        => Assert.Empty(await DescribeAsync(new WorkOrderAgreementTerms { AccessNotes = "Ask for the key" }));

    private static Task<IReadOnlyList<string>> DescribeAsync(WorkOrderAgreementTerms terms)
    {
        var agreement = new Agreement { Currency = "USD" };
        agreement.Put(terms);

        return new WorkOrderAgreementPartDescriber(new PassThroughStringLocalizer<WorkOrderAgreementPartDescriber>()).DescribeTermsAsync(agreement, TestContext.Current.CancellationToken);
    }
}
