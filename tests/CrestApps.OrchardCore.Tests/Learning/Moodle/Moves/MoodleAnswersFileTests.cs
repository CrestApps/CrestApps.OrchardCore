using System.Text;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The file that takes the answers of a move to another site.
/// </summary>
public sealed class MoodleAnswersFileTests
{
    [Fact]
    public async Task AFile_IsReadAsItWasWritten()
    {
        // Arrange
        var file = new MoodleAnswersFile { SiteKey = "moodle:test", Answers = { ["role:5"] = "learner" } };
        var content = System.Text.Json.JsonSerializer.Serialize(file, MoodleAnswersFile.SerializerOptions);

        // Act
        var read = await ReadAsync(content);

        // Assert
        Assert.Equal("moodle:test", read.SiteKey);
        Assert.Equal("learner", Assert.Single(read.Answers).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    [InlineData("""{ "format": "something-else", "siteKey": "s", "answers": { "a": "b" } }""")]
    [InlineData("""{ "format": "moodle-move-answers", "answers": { "a": "b" } }""")]
    [InlineData("""{ "format": "moodle-move-answers", "siteKey": "s", "answers": {} }""")]
    [InlineData("""{ "format": "moodle-move-answers", "siteKey": "s", "answers": null }""")]
    [InlineData("""{ "format": "moodle-move-answers", "siteKey": "s", "answers": { "a": null } }""")]
    [InlineData("""{ "format": "moodle-move-answers", "siteKey": "s", "answers": { "": "b" } }""")]
    public async Task AFileThatIsNoAnswersFile_IsRefused(string content)
        => Assert.Null(await ReadAsync(content));

    [Fact]
    public async Task AnAnswerThatIsTooLong_IsRefused()
        => Assert.Null(await ReadAsync($$"""{ "format": "moodle-move-answers", "siteKey": "s", "answers": { "a": "{{new string('x', 401)}}" } }"""));

    private static async Task<MoodleAnswersFile> ReadAsync(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        return await MoodleAnswersFile.ReadAsync(stream, TestContext.Current.CancellationToken);
    }
}
