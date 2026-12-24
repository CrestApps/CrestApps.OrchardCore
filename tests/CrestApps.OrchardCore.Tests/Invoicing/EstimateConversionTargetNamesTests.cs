using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// What an estimate's section becomes when accepted reads as words, not as its technical name, when no record kind
/// names it.
/// </summary>
public sealed class EstimateConversionTargetNamesTests
{
    [Theory]
    [InlineData("PurchaseRequisition", "Purchase Requisition")]
    [InlineData("WorkOrder", "Work Order")]
    [InlineData("Project", "Project")]
    [InlineData("RFQ", "RFQ")]
    [InlineData("RFQItem", "RFQ Item")]
    public void ATechnicalName_ReadsAsWords(string target, string expected)
    {
        // Act
        var name = EstimateConversionTargetNames.Words(target);

        // Assert
        Assert.Equal(expected, name);
    }
}
