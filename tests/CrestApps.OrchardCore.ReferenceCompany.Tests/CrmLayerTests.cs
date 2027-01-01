using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

public sealed class CrmLayerTests : IClassFixture<CrmLayerSite>
{
    private readonly CrmLayerSite _site;
    private readonly CrmAnswers _answers;

    public CrmLayerTests(CrmLayerSite site)
    {
        _site = site;
        _answers = new ReferenceAnswers(site.Tables).Crm;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.Crm);

    [Theory]
    [InlineData("Phone")]
    [InlineData("SMS")]
    [InlineData("Email")]
    public async Task LeadsThatMayBeContacted_AreTheOnesTheSiteWouldContact(string channel)
    {
        var actual = await _site.InTenantAsync(async services =>
        {
            var open = (await services.GetRequiredService<ISession>().QueryIndex<LeadIndex>(index => index.Latest && !index.IsClosed).ListAsync(TestContext.Current.CancellationToken)).Select(index => index.ContentItemId).ToHashSet(StringComparer.Ordinal);
            var consent = services.GetRequiredService<IConsentService>();
            var allowed = new List<string>();

            foreach (var lead in _site.Tables["leads"])
            {
                var id = ReferenceId.For("lead", lead.Key);
                var phone = lead["sharesNumberWith"] is { } other ? _site.Tables.Find("leads", other)["phone"] : lead["phone"];
                var address = channel == "Email" ? lead["email"] : phone;

                if (!open.Contains(id) || address is null)
                {
                    continue;
                }

                var status = await consent.GetAsync(new ConsentQuery { Channel = channel, Address = address, ContactKind = ConsentContactKinds.Contact, ContactId = id }, TestContext.Current.CancellationToken);

                if (!status.HasOptedOut)
                {
                    allowed.Add(lead.Key);
                }
            }

            return allowed;
        });

        Assert.NotEmpty(actual);
        Assert.Equal(_answers.MayBeContacted(channel), actual.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task PipelineReport_HasTheAmountsOfTheAnswers()
    {
        var rows = await _site.InTenantAsync(async services =>
        {
            var document = await services.GetRequiredService<IReportManager>().GetReport("omnichannel-opportunity-pipeline").RunAsync(new ReportContext(new ReportFilter()), TestContext.Current.CancellationToken);

            return document.Sections[0].Rows.Select(row => string.Join(" | ", row.Cells)).ToList();
        });

        var open = _answers.Opportunities.Values.Where(opportunity => opportunity.IsOpen).ToList();
        string[] order = ["Prospecting", "Qualification", "Proposal", "Negotiation"];

        Assert.Equal([.. order.Select(stage => Describe(stage, [.. open.Where(opportunity => opportunity.Stage == stage)])), Describe("Open pipeline", open)], rows);

        static string Describe(string name, List<OpportunityAnswer> opportunities)
            => string.Create(CultureInfo.InvariantCulture, $"{name} | {opportunities.Count} | {opportunities.Sum(opportunity => opportunity.Amount):N2} | {opportunities.Sum(opportunity => opportunity.Weighted):N2}");
    }

    [Theory]
    [InlineData("ruben-castillo")]
    [InlineData("grace-holloway")]
    [InlineData("marisol-vega")]
    public async Task PlannedActivities_AreTheOnesOnThePersonsList(string assignee)
    {
        var userId = ReferenceId.For("user", _site.Tables.Find("staff", assignee)["userName"]);
        var page = await _site.InTenantAsync(services => services.GetRequiredService<IOmnichannelActivityManager>().PageManualScheduledAsync(userId, 1, 100, new ListOmnichannelActivityFilter(), TestContext.Current.CancellationToken));

        Assert.Equal(
            _answers.Planned.Where(activity => activity.Assignee == assignee).Select(activity => (ReferenceId.For("activity", activity.Key), ReferenceSeedContext.ToUtc(activity.ScheduledAt))).Order(),
            page.Entries.Select(activity => (activity.ItemId, activity.ScheduledUtc)).Order());
    }
}
