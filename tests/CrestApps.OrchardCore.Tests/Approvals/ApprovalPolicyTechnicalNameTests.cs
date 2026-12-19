using CrestApps.OrchardCore.Approvals.Drivers;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// A policy's technical name follows its title, as the editor's generator writes it, when none is typed.
/// </summary>
public sealed class ApprovalPolicyTechnicalNameTests
{
    [Theory]
    [InlineData("Pay run approval", "PayRunApproval")]
    [InlineData("  expense   reports ", "ExpenseReports")]
    [InlineData("Time & expenses", "TimeExpenses")]
    [InlineData("2026 travel", "Travel")]
    public void TheTitle_GivesTheTechnicalName(string title, string expected)
    {
        // Act
        var name = ApprovalPolicyDisplayDriver.TechnicalName(title);

        // Assert
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("!!! 42")]
    public void ATitleWithoutLetters_GivesNoName(string title)
    {
        // Act
        var name = ApprovalPolicyDisplayDriver.TechnicalName(title);

        // Assert
        Assert.Null(name);
    }
}
