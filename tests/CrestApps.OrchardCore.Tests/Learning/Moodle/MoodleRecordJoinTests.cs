using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// Rows are read together with the rows that belong to them, from tables that are too large to keep in memory.
/// </summary>
public sealed class MoodleRecordJoinTests
{
    [Fact]
    public async Task EachRow_HasItsOwnRows_AndThoseOfNobodyAreLeftOut()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add("parent", "1").Add("parent", "2").Add("parent", "3")
            .Add("child", "a", ("parentid", "9"))
            .Add("child", "b", ("parentid", "1")).Add("child", "c", ("parentid", "1"))
            .Add("child", "d", ("parentid", "3")).Add("child", "e")
            .Add("other", "x", ("owner", "2"));

        // Act
        var read = await ReadAsync(source, ("child", "parentid"), ("other", "owner"));

        // Assert
        Assert.Equal(["1: b,c", "2: x", "3: d"], read);
    }

    [Fact]
    public async Task ATableInAnotherOrder_StopsTheRead_InsteadOfLosingRows()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add("parent", "1").Add("parent", "2")
            .Add("child", "a", ("parentid", "2")).Add("child", "b", ("parentid", "1"));

        // Act & Assert
        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(source, ("child", "parentid")));
    }

    [Fact]
    public async Task AGroupThatIsNotWrittenTogether_StopsTheRead()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add("parent", "1", ("group", "a")).Add("parent", "2", ("group", "b")).Add("parent", "3", ("group", "a"))
            .Add("child", "x", ("group", "a"));

        // Act & Assert
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in source.ReadGroupsAsync("parent", record => record.Get("group"), [("child", "group")], TestContext.Current.CancellationToken))
            {
            }
        });
    }

    private static async Task<List<string>> ReadAsync(StubRecordSource source, params (string Table, string Column)[] children)
    {
        var read = new List<string>();

        await foreach (var record in source.ReadWithChildrenAsync("parent", children, TestContext.Current.CancellationToken))
        {
            read.Add($"{record.Id}: {string.Join(',', record.Children.Select(child => child.Id))}");
        }

        return read;
    }
}
