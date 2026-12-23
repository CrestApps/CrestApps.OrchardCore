using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A client sees the estimates that were sent to them, and never one that staff wrote and threw away.
/// </summary>
public sealed class EstimatePortalTests
{
    [Theory]
    [InlineData(EstimateStatus.Draft, false, false)]
    [InlineData(EstimateStatus.Canceled, false, false)]
    [InlineData(EstimateStatus.Sent, true, true)]
    [InlineData(EstimateStatus.Canceled, true, true)]
    [InlineData(EstimateStatus.Declined, true, true)]
    [InlineData(EstimateStatus.Expired, true, true)]
    [InlineData(EstimateStatus.Invoiced, true, true)]
    public void OnlyWhatWasSent_IsShownToTheClient(EstimateStatus status, bool wasSent, bool isShown)
        => Assert.Equal(isShown, EstimatePortalService.IsSent(new Estimate { Status = status, SentUtc = wasSent ? InvoicingTestHarness.Now : null }));
}
