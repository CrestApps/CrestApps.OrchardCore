using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Services on the path of a call take their time from <c>IClock</c> or a <see cref="TimeProvider"/>, and nothing in them
/// is left to chance. A simulation that moves the time itself can then repeat a run.
/// </summary>
public sealed partial class CallPathTimeArchitectureTests
{
    private static readonly string[] _projects =
    [
        "src/Core/CrestApps.OrchardCore.ContactCenter.Core",
        "src/Core/CrestApps.OrchardCore.OutboundRules.Core",
        "src/Core/CrestApps.OrchardCore.Telephony.Core",
        "src/Core/CrestApps.OrchardCore.Telnyx.Core",
        "src/Modules/CrestApps.OrchardCore.ContactCenter",
        "src/Modules/CrestApps.OrchardCore.OutboundRules",
        "src/Modules/CrestApps.OrchardCore.Telephony",
        "src/Modules/CrestApps.OrchardCore.Telnyx",
    ];

    // What waits for something that really takes time, whatever the clock of the site says.
    private static readonly Dictionary<string, string> _realTime = new(StringComparer.Ordinal)
    {
        ["DefaultTelephonyInteractionStore.cs"] = "Waits for a database another writer holds.",
        ["TelnyxRecordingIngestJobStore.cs"] = "Waits for a database another writer holds.",
        ["TelnyxContactCenterVoiceMediaSession.cs"] = "Waits for a live audio socket to be replaced.",
    };

    [Fact]
    public void Services_TakeTheirTimeFromAProvider()
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var separator = Path.DirectorySeparatorChar;

        // Act
        var found = _projects
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .SelectMany(path => File.ReadLines(path).Select((line, index) => (Path: path, Line: index + 1, Text: line.Trim())))
            .Where(item => !item.Text.StartsWith("//", StringComparison.Ordinal) && RealTime().IsMatch(item.Text))
            .ToArray();
        var unexpected = found.Where(item => !_realTime.ContainsKey(Path.GetFileName(item.Path))).Select(item => $"{Path.GetRelativePath(root, item.Path)}:{item.Line}: {item.Text}");
        var stale = _realTime.Keys.Except(found.Select(item => Path.GetFileName(item.Path)), StringComparer.Ordinal);

        // Assert
        Assert.Empty(unexpected);
        Assert.Empty(stale);
    }

    // Task.Delay with one comma has no provider: its arguments are the delay and the token.
    [GeneratedRegex(@"Random\.Shared|new Random\(|DateTime(Offset)?\.(UtcNow|Now)|new Timer\(|new PeriodicTimer\(|Task\.Delay\((?!.*([tT]imeProvider|[cC]lock))")]
    private static partial Regex RealTime();
}
