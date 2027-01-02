using CrestApps.OrchardCore.AI.Calls;

namespace CrestApps.OrchardCore.Tests.AI.Calls;

/// <summary>
/// A search that finds nothing with all its words falls back to the records that have most of them, and says so.
/// </summary>
public sealed class ClosestSearchTests
{
    private static readonly string[] _records = ["Atlas Office Wholesale", "Summit Ridge School", "Summit Safety Products", "The Oak", "The Pine"];

    [Theory]
    [InlineData("summit", "Summit Ridge School|Summit Safety Products", null)]
    [InlineData("wholesale atlas", "Atlas Office Wholesale", null)]
    [InlineData("copy paper atlas", "Atlas Office Wholesale", "atlas")]
    [InlineData("The Summit Ridge School", "Summit Ridge School", "Summit Ridge School")]
    [InlineData("zebra lion", "", null)]
    [InlineData("zebra", "", null)]
    [InlineData(null, "Atlas Office Wholesale|Summit Ridge School|Summit Safety Products|The Oak|The Pine", null)]
    public async Task TheClosestRecords_AreFound(string search, string expected, string keptWords)
    {
        // Act
        var (found, note) = await ClosestSearch.RunAsync(search, text => Task.FromResult(Find(text)), records => records.Length);

        // Assert
        Assert.Equal(expected, string.Join('|', found));
        Assert.Equal(keptWords is null ? null : $"Nothing has every word of '{search}'. These have '{keptWords}'.", note);
    }

    [Fact]
    public async Task ASearchThatFindsSomething_RunsOnce()
    {
        // Arrange
        var runs = 0;

        // Act
        await ClosestSearch.RunAsync("summit ridge", text =>
        {
            runs++;

            return Task.FromResult(Find(text));
        }, records => records.Length);

        // Assert
        Assert.Equal(1, runs);
    }

    private static string[] Find(string text)
        => [.. _records.Where(record => (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => record.Contains(word, StringComparison.OrdinalIgnoreCase)))];
}
