using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Controllers;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The ticket page saves its details, properties and planning with one Save button; only the planning values the agent
/// changed are applied, so a save never overwrites what someone else changed meanwhile. Timeline entries and the
/// sidebar name the channel a ticket came in through in words.
/// </summary>
public sealed class TicketPageUxTests
{
    [Fact]
    public void PlanningValueChanged_ComparesThePostedValueWithTheLoadedOne()
    {
        // Arrange
        var form = Form(new()
        {
            ["Planning.Impact"] = "High",
            ["loadedPlanning.Impact"] = "Low",
            ["Planning.Urgency"] = " Medium ",
            ["loadedPlanning.Urgency"] = "Medium",
            ["Planning.Estimate"] = "2h",
        });

        // Act and assert
        Assert.True(TicketSaveForm.PlanningValueChanged(form, "Impact"));
        Assert.False(TicketSaveForm.PlanningValueChanged(form, "Urgency"));

        // A value with nothing loaded counts as changed from empty; a value that is not posted is not changed.
        Assert.True(TicketSaveForm.PlanningValueChanged(form, "Estimate"));
        Assert.False(TicketSaveForm.PlanningValueChanged(form, "BillingType"));
        Assert.True(TicketSaveForm.PlanningChanged(form));
    }

    [Fact]
    public void PlanningChanged_IsFalse_WhenEveryPostedValueIsTheLoadedOne()
    {
        // Arrange
        var form = Form(new()
        {
            ["Planning.Impact"] = "Low",
            ["loadedPlanning.Impact"] = "Low",
            ["Planning.AgreementId"] = string.Empty,
            ["loadedPlanning.AgreementId"] = string.Empty,
        });

        // Act and assert
        Assert.False(TicketSaveForm.PlanningChanged(form));
        Assert.False(TicketSaveForm.PlanningChanged(null));
    }

    [Fact]
    public void HasChanges_IsTrue_OnlyWhenSomethingIsSet()
    {
        Assert.False(TicketSaveForm.HasChanges(new TicketUpdate()));
        Assert.True(TicketSaveForm.HasChanges(new TicketUpdate { StatusId = "solved" }));
        Assert.True(TicketSaveForm.HasChanges(new TicketUpdate { SetPlanning = true }));
    }

    [Theory]
    [InlineData(TicketsConstants.Channels.Agent, null)]
    [InlineData("agent", null)]
    [InlineData(TicketsConstants.Channels.Portal, TicketsConstants.Channels.Portal)]
    [InlineData(null, null)]
    public void EntryChannel_LeavesTheAdminsOwnEntriesWithoutAChannel(string channel, string expected)
        => Assert.Equal(expected, DefaultTicketService.EntryChannel(channel));

    [Fact]
    public void ChannelNames_NameEveryChannelInWords()
    {
        // Arrange
        var S = RecipeRoundTrip.Localizer<TicketPageUxTests>();

        // Act and assert
        Assert.Equal("Opened by an agent", TicketChannelNames.Get(S, TicketsConstants.Channels.Agent));
        Assert.Equal("Customer portal", TicketChannelNames.Get(S, TicketsConstants.Channels.Portal));
        Assert.Equal("Recurring schedule", TicketChannelNames.Get(S, DefaultRecurringTicketService.Channel));
        Assert.Equal("RMM alert", TicketChannelNames.Get(S, "Rmm"));
        Assert.Equal("Custom", TicketChannelNames.Get(S, "Custom"));
        Assert.Null(TicketChannelNames.Get(S, null));
    }

    private static FormCollection Form(Dictionary<string, StringValues> values)
        => new(values);
}
