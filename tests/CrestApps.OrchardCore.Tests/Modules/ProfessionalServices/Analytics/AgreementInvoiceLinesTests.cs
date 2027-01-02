using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// What an invoice line of Agreement Billing is credited to: its agreement, and the project whose milestone it bills.
/// </summary>
public sealed class AgreementInvoiceLinesTests
{
    [Theory]
    [InlineData("Agreement", "agr-1", "agr-1")]
    [InlineData("Agreement", "agr-1|milestone:m-1", "agr-1")]
    [InlineData("Agreement", "", null)]
    [InlineData("Agreement", null, null)]
    [InlineData("BillableItem", "agr-1", null)]
    [InlineData(null, "agr-1", null)]
    public void AgreementOf_ReadsOnlyLinesAnAgreementBilled(string sourceType, string sourceId, string expected)
        => Assert.Equal(expected, AgreementInvoiceLines.AgreementOf(sourceType, sourceId));

    [Fact]
    public void ProjectOf_IsTheProjectTheMilestoneIsDueOn()
    {
        // Arrange: milestones due on a task by its kind and id, by its id, by its number, by a task nobody has, and by date.
        var projects = AgreementInvoiceLines.ProjectsByMilestone(
            [("agr-1", "m-1", "ProjectTask:task-1"), ("agr-1", "m-2", "task-2"), ("agr-2", "m-1", "ProjectTask:PRJ-3-1"), ("agr-2", "m-2", "ProjectTask:gone"), ("agr-2", "m-3", null)],
            [("task-1", "PRJ-1-1", "project-1"), ("task-2", "PRJ-2-1", "project-2"), ("task-3", "PRJ-3-1", "project-3")]);

        // Act
        string Of(string line) => AgreementInvoiceLines.ProjectOf(line, projects);

        // Assert: the same milestone id in two agreements is two milestones.
        Assert.Equal("project-1", Of("agr-1|milestone:m-1"));
        Assert.Equal("project-2", Of("agr-1|milestone:m-2"));
        Assert.Equal("project-3", Of("agr-2|milestone:m-1"));
        Assert.Null(Of("agr-2|milestone:m-2"));
        Assert.Null(Of("agr-2|milestone:m-3"));
        Assert.Null(Of("agr-1"));
        Assert.Null(Of(null));
    }
}
