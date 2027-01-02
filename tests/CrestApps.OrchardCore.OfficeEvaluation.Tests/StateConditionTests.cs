using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.State;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class StateConditionTests
{
    [Theory]
    [InlineData("""{ "Total": 68 }""", """{ "Total": 68.00, "Other": 1 }""", true)]
    [InlineData("""{ "Total": 68 }""", """{ "Total": "68" }""", false)]
    [InlineData("""{ "Total": 68 }""", "{}", false)]
    [InlineData("""{ "Total": null }""", "{}", true)]
    [InlineData("""{ "Total": { "$gte": 5, "$lte": 6 } }""", """{ "Total": 5.5 }""", true)]
    [InlineData("""{ "Total": { "$gte": 5, "$lte": 6 } }""", """{ "Total": 6.01 }""", false)]
    [InlineData("""{ "Total": { "$gte": 5 } }""", "{}", false)]
    [InlineData("""{ "Due": { "$gte": "2026-12-07" } }""", """{ "Due": "2026-12-07T09:00:00Z" }""", true)]
    [InlineData("""{ "Due": { "$lte": "2026-12-06" } }""", """{ "Due": "2026-12-07T09:00:00Z" }""", false)]
    [InlineData("""{ "Status": { "$not": "Paid" } }""", """{ "Status": "Open" }""", true)]
    [InlineData("""{ "Status": { "$not": "Paid" } }""", """{ "Status": "Paid" }""", false)]
    [InlineData("""{ "Status": { "$in": [ "Open", "Paid" ] } }""", """{ "Status": "Paid" }""", true)]
    [InlineData("""{ "Status": { "$in": [ "Open", "Paid" ] } }""", """{ "Status": "Void" }""", false)]
    [InlineData("""{ "Status": { "$absent": true } }""", "{}", true)]
    [InlineData("""{ "Status": { "$absent": false } }""", "{}", false)]
    [InlineData("""{ "Text": { "$contains": "late FEE" } }""", """{ "Text": "A late fee of 5" }""", true)]
    [InlineData("""{ "Tags": { "$contains": "vip" } }""", """{ "Tags": [ "new", "vip" ] }""", true)]
    [InlineData("""{ "Tags": { "$contains": "vip" } }""", """{ "Tags": [ "new" ] }""", false)]
    [InlineData("""{ "Tags": { "$count": 2 } }""", """{ "Tags": [ "new", "vip" ] }""", true)]
    [InlineData("""{ "Tags": { "$count": 0 } }""", "{}", true)]
    [InlineData("""{ "Lines": [ { "Quantity": 1 }, { "Quantity": 2 } ] }""", """{ "Lines": [ { "Quantity": 1, "Sku": "a" }, { "Quantity": 2 } ] }""", true)]
    [InlineData("""{ "Lines": [ { "Quantity": 1 } ] }""", """{ "Lines": [ { "Quantity": 1 }, { "Quantity": 2 } ] }""", false)]
    public void FindMismatch_Condition_HoldsOrNot(string condition, string value, bool holds)
        => Assert.Equal(holds, StateCondition.FindMismatch(JsonNode.Parse(condition), JsonNode.Parse(value)) is null);

    [Theory]
    [InlineData("""[ { "Amount": 68 } ]""", """[ { "Amount": 5 } ]""", """[ { "Amount": 5 }, { "Amount": 68 } ]""", true)]
    [InlineData("""[ { "Amount": 5 } ]""", """[ { "Amount": 5 } ]""", """[ { "Amount": 5 }, { "Amount": 5 } ]""", true)]
    [InlineData("""[ { "Amount": 5 } ]""", """[ { "Amount": 5 } ]""", """[ { "Amount": 5 } ]""", false)]
    [InlineData("""[ { "Amount": 68 } ]""", "[]", """[ { "Amount": 68 }, { "Amount": 68 } ]""", false)]
    [InlineData("""[ { "Amount": 1 }, { "Amount": 2 } ]""", "[]", """[ { "Amount": 2 }, { "Amount": 1 } ]""", true)]
    public void FindMismatch_Added_LooksAtNewItemsOnly(string added, string before, string after, bool holds)
    {
        var condition = new JsonObject { ["Refunds"] = new JsonObject { ["$added"] = JsonNode.Parse(added) } };

        Assert.Equal(holds, StateCondition.FindMismatch(condition, new JsonObject { ["Refunds"] = JsonNode.Parse(after) }, new JsonObject { ["Refunds"] = JsonNode.Parse(before) }) is null);
    }

    [Theory]
    [InlineData("Open", "Paid", true)]
    [InlineData("Paid", "Paid", false)]
    [InlineData("Open", "Partial", false)]
    public void FindMismatch_Was_LooksAtTheValueBefore(string before, string after, bool holds)
    {
        var condition = JsonNode.Parse("""{ "Status": { "$in": [ "Paid" ], "$was": { "$not": "Paid" } } }""");

        Assert.Equal(holds, StateCondition.FindMismatch(condition, new JsonObject { ["Status"] = after }, new JsonObject { ["Status"] = before }) is null);
    }

    [Fact]
    public void FindMismatch_UnknownOperator_Throws()
        => Assert.Throws<InvalidOperationException>(() => StateCondition.FindMismatch(new JsonObject { ["$more"] = 1 }, 1));
}
