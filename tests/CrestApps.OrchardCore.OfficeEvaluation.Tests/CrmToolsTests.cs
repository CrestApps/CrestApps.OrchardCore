using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Leads, opportunities, contacts and follow-ups, as a salesperson of the reference company works with them through the tools.
/// </summary>
public sealed class CrmToolsTests : IClassFixture<OfficeSiteFixture>
{
    private const string Salesperson = "ruben.castillo";
    private const string BillingClerk = "bella.tran";

    private readonly OfficeSite _site;

    public CrmToolsTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Fact]
    public async Task TwoPeopleWithOneName_AreBothListed_WithWhatTellsThemApart()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        // Act
        var found = await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = "lead", ["search"] = "Blake Jordan" });

        // Assert
        Assert.Equal(["Blake Marina", "Cypress Point Hotel"], found["items"].AsArray().Select(lead => lead["company"].GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.All(found["items"].AsArray(), lead => Assert.Equal("Jordan Blake", lead["name"].GetValue<string>()));
    }

    [Theory]
    [InlineData("opportunity", "Granite Peak", "Hardware lab: workbenches|Second floor: desks and chairs for 40")]
    [InlineData("opportunity", "Granite Peak lab", "Hardware lab: workbenches")]
    [InlineData("contact", "Northside Xenia", "Xenia Page")]
    public async Task ADealOrContact_IsFoundByItsCustomerToo(string kind, string search, string expected)
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        // Act
        var found = await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = kind, ["search"] = search });

        // Assert
        Assert.Equal(expected, string.Join('|', found["items"].AsArray().Select(item => item["name"].GetValue<string>()).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task Leads_AreFilteredByStatusRatingAndOwner()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        // Act
        var hot = await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = "lead", ["status"] = "open - not contacted", ["rating"] = "Hot", ["owner"] = "me" });
        var unknown = await ruben.CallAsync("listCrmRecords", new JsonObject { ["kind"] = "lead", ["status"] = "Sleeping" });
        var misplaced = await ruben.CallAsync("listCrmRecords", new JsonObject { ["kind"] = "lead", ["stage"] = "Proposal" });

        // Assert
        Assert.Equal(["Delia Storm", "Kay Summers"], hot["items"].AsArray().Select(lead => lead["name"].GetValue<string>()).Order(StringComparer.Ordinal));
        Assert.Contains("There are: Open - Not Contacted", unknown, StringComparison.Ordinal);
        Assert.Contains("stage is a filter for records of the kind opportunity", misplaced, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeal_MovesToAStage_WithItsProbabilityAmountAndDay()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);
        var deal = (await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = "opportunity", ["search"] = "Library shelving" }))["items"][0]["id"].GetValue<string>();

        // Act
        var moved = await CallAsync(ruben, "saveCrmRecord", new JsonObject { ["id"] = deal, ["stage"] = "negotiation", ["amount"] = 14900, ["closeDate"] = "2026-12-18", ["probability"] = 0 });
        var wrong = await ruben.CallAsync("saveCrmRecord", new JsonObject { ["id"] = deal, ["stage"] = "Nearly there", ["amount"] = 1 });
        var ofALead = await ruben.CallAsync("saveCrmRecord", new JsonObject { ["id"] = deal, ["status"] = "Nurturing" });
        var after = await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = "opportunity", ["search"] = "Library shelving" });

        // Assert: what was refused changed nothing, its amount included.
        Assert.Equal("Negotiation", moved["record"]["stage"].GetValue<string>());
        Assert.Contains("There are: Prospecting", wrong, StringComparison.Ordinal);
        Assert.Contains("status is for a lead", ofALead, StringComparison.Ordinal);
        Assert.Equal(
            ("Negotiation", 75, 14900m, "2026-12-18"),
            (after["items"][0]["stage"].GetValue<string>(), after["items"][0]["probability"].GetValue<int>(), after["items"][0]["amount"].GetValue<decimal>(), after["items"][0]["closeDate"].GetValue<string>()));
    }

    [Fact]
    public async Task AContactWithoutAnAccount_IsFound_WhenAnAccountHasTheSameWord()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        await CallAsync(ruben, "saveCrmRecord", new JsonObject { ["kind"] = "contact", ["fields"] = new JsonObject { ["FirstName"] = "Wren", ["LastName"] = "Northside" } });

        // Act
        var found = await CallAsync(ruben, "listCrmRecords", new JsonObject { ["kind"] = "contact", ["search"] = "Northside" });

        // Assert
        var names = found["items"].AsArray().Select(item => item["name"].GetValue<string>()).ToArray();

        Assert.Contains("Wren Northside", names);
        Assert.Contains("Xenia Page", names);
    }

    [Fact]
    public async Task ANewDeal_KeepsTheProbabilityItIsGiven_WithoutAStage()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        // Act
        var created = await CallAsync(ruben, "saveCrmRecord", new JsonObject { ["kind"] = "opportunity", ["name"] = "Reading room chairs", ["probability"] = 35 });

        // Assert
        Assert.Equal(("Prospecting", 35), (created["record"]["stage"].GetValue<string>(), created["record"]["probability"].GetValue<int>()));
    }

    [Fact]
    public async Task ANewLead_IsEnteredFollowedUpAndCompleted()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);

        // Act
        var created = await CallAsync(ruben, "saveCrmRecord", new JsonObject
        {
            ["kind"] = "lead",
            ["fields"] = new JsonObject { ["FirstName"] = "Nadia", ["LastName"] = "Brook" },
            ["company"] = "Brook Bakery",
            ["source"] = "Referral",
            ["owner"] = "me",
            ["addPhoneNumber"] = "+18305550199",
            ["addEmailAddress"] = "nadia@brook-bakery.example.com",
        });
        var lead = created["record"]["id"].GetValue<string>();
        var planned = await CallAsync(ruben, "createOmnichannelActivity", new JsonObject { ["contactId"] = lead, ["scheduledAt"] = "2026-12-14T10:00", ["instructions"] = "Ask about the counter" });
        var activity = planned["created"]["id"].GetValue<string>();
        await CallAsync(ruben, "updateOmnichannelActivities", new JsonObject { ["ids"] = new JsonArray(activity), ["scheduledAt"] = "2026-12-15T11:30", ["subject"] = "sales follow-up" });
        var read = await CallAsync(ruben, "getOmnichannelActivity", new JsonObject { ["id"] = activity });
        var listed = await CallAsync(ruben, "listOmnichannelActivities", new JsonObject { ["scope"] = "contact", ["contactContentItemId"] = lead });

        var unknown = await ruben.CallAsync("completeOmnichannelActivity", new JsonObject { ["id"] = activity, ["dispositionId"] = "Sold" });
        var completed = await CallAsync(ruben, "completeOmnichannelActivity", new JsonObject { ["id"] = activity, ["dispositionId"] = "answered", ["notes"] = "Wants a walnut counter." });

        // Assert
        Assert.Equal("Nadia Brook", created["record"]["name"].GetValue<string>());
        Assert.Equal("Open - Not Contacted", created["record"]["status"].GetValue<string>());
        Assert.Equal("+18305550199", created["record"]["phoneNumbers"][0]["number"].GetValue<string>());
        Assert.Equal("2026-12-15T11:30:00-06:00", Assert.Single(listed["items"].AsArray())["scheduled"].GetValue<string>());
        Assert.Contains("Ask about the counter", read.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(["Answered", "Left a message", "Not interested"], read["dispositions"].AsArray().Select(disposition => disposition["name"].GetValue<string>()));
        Assert.Contains("It offers: Answered, Left a message, Not interested", unknown, StringComparison.Ordinal);
        Assert.Contains("Answered", completed.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConvertedLead_AndPeopleWithoutThePermission_AreRefused()
    {
        // Arrange
        var ruben = new PersonaToolCaller(_site, Salesperson);
        var bella = new PersonaToolCaller(_site, BillingClerk);
        var change = new JsonObject { ["id"] = ReferenceId.For("lead", "lead-tess-alder"), ["status"] = "Nurturing" };

        // Act & Assert
        Assert.False(await ruben.IsPermittedAsync("saveCrmRecord", new JsonObject { ["id"] = ReferenceId.For("lead", "lead-mira-ibarra"), ["status"] = "Nurturing" }));
        Assert.True(await ruben.IsPermittedAsync("saveCrmRecord", change));
        Assert.False(await bella.IsPermittedAsync("saveCrmRecord", change));
        Assert.False(await bella.IsPermittedAsync("createOmnichannelActivity", new JsonObject { ["contactId"] = ReferenceId.For("lead", "lead-tess-alder"), ["scheduledAt"] = "2026-12-14T10:00" }));
    }

    private static async Task<JsonNode> CallAsync(PersonaToolCaller caller, string tool, JsonObject arguments)
    {
        Assert.True(await caller.IsPermittedAsync(tool, arguments), $"{tool} is not permitted.");

        var result = await caller.CallAsync(tool, arguments);

        Assert.True(result.StartsWith('{'), $"{tool}: {result}");

        return JsonNode.Parse(result);
    }
}
