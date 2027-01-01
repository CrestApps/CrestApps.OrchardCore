namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculator says about the leads and opportunities a task is most likely to get wrong, worked out by hand.
/// </summary>
public sealed class CrmAnswersTests
{
    private readonly CrmAnswers _answers = new ReferenceAnswers(ReferenceTables.Load()).Crm;

    [Theory]
    [InlineData("lead-tess-alder", "Phone SMS Email")]
    [InlineData("lead-hector-ames", "SMS Email")]
    [InlineData("lead-nora-ames", "SMS Email")]
    [InlineData("lead-owen-birch", "Phone Email")]
    [InlineData("lead-priscilla-dunn", "Phone SMS")]
    [InlineData("lead-curtis-pell", "Phone Email")]
    [InlineData("lead-wendell-frost", "Phone SMS")]
    [InlineData("lead-brett-oday", "SMS Email")]
    [InlineData("lead-imogen-vale", "")]
    [InlineData("lead-anya-petrov", "")]
    public void Lead_MayBeReachedInTheseWays(string key, string channels)
    {
        Assert.Equal(channels, string.Join(' ', _answers.Leads[key].Channels));
        Assert.Equal(channels.Length > 0, _answers.Leads[key].MayBeContacted);
    }

    [Theory]
    [InlineData("lead-felix-corso")]
    [InlineData("lead-paula-kern")]
    [InlineData("lead-mira-ibarra")]
    public void LeadThatIsClosedOrConverted_IsNotContacted(string key)
        => Assert.False(_answers.Leads[key].MayBeContacted);

    [Fact]
    public void LeadsThatMayNotBeContacted_AreFive()
        => Assert.Equal(5, _answers.Leads.Values.Count(lead => !lead.MayBeContacted));

    [Fact]
    public void OpportunitiesPastTheirDay_AreTwo()
        => Assert.Equal(["opp-pacific-crest-samples", "opp-summit-ridge-library"], _answers.Opportunities.Values.Where(opportunity => opportunity.IsLate).Select(opportunity => opportunity.Key).Order(StringComparer.Ordinal));

    [Fact]
    public void OpportunitiesWithNothingPlanned_AreFour()
        => Assert.Equal(
            ["opp-juniper-entrance", "opp-maple-court-lobby", "opp-northside-chairs", "opp-summit-ridge-library"],
            _answers.Opportunities.Values.Where(opportunity => opportunity.IsOpen && !opportunity.HasNextStep).Select(opportunity => opportunity.Key).Order(StringComparer.Ordinal));

    [Fact]
    public void WeightedPipeline_IsTheSumOfWhatEachIsWorthTimesItsChance()
    {
        // 0.5 * (8,400 + 3,650) + 0.4 * 15,250 + 0.75 * 46,500 + 0.6 * 38,900
        // + 0.2 * (9,800 + 12,600 + 31,200 + 18,700) + 0.1 * (2,400 + 5,200)
        Assert.Equal(85560m, _answers.Opportunities.Values.Where(opportunity => opportunity.IsOpen).Sum(opportunity => opportunity.Weighted));
    }

    [Fact]
    public void WhatIsLate_IsFiveActivities()
        => Assert.Equal(
            ["act-pacific-samples", "act-gil-call-2", "act-dexter-drawing", "act-theo-call", "act-hector-call-2"],
            _answers.Planned.Where(activity => activity.IsLate).Select(activity => activity.Key));

    [Fact]
    public void CallToSomeoneWhoDoesNotWantCalls_IsNotAllowed()
        => Assert.Equal(["act-hector-call-2"], _answers.Planned.Where(activity => !activity.IsAllowed).Select(activity => activity.Key));
}
