using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.Core.Indexes;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// What people did in the packages of a Moodle site moved to a running site, where they go on.
/// </summary>
public sealed class MoodlePackageMoveTests
{
    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task EveryAttemptOfTheLab_IsKept_AndAHalfFinishedPackageGoesOn(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-packages");
        var source = await site.AddSourceAsync(version, "FORK-1");

        // Act
        var predicted = await site.MoveAsync(source, isDryRun: true, answerWith: key => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge");
        var moved = await site.MoveAsync(source);
        var again = await site.MoveAsync(source);
        var compared = await site.CompareAsync(source);

        // Assert
        var states = await GetStatesAsync(site);
        Assert.Equal(
            [
                "ada: 2 attempts, 40 failed; 90 passed, from 2025-01-18 12:00 to 2025-01-19 12:15, passed",
                "bruno: 1 attempts, - open, from 2025-01-20 12:00 to 2025-01-20 12:15, incomplete 3 page=3;seen=1,2",
            ],
            states.Select(state => $"{state.Person}: {Describe(state.State)}").Order(StringComparer.Ordinal));
        Assert.Equal(2, moved.Count(IsHistory));
        Assert.Equal(MoodleMoveSite.Describe(predicted, MoodleLedgerKinds.PackageHistory), MoodleMoveSite.Describe(moved, MoodleLedgerKinds.PackageHistory));
        Assert.All(again.Where(IsHistory).Concat(compared.Where(IsHistory)), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));

        // Bruno goes on where they stopped in Moodle. Ada finished the course, so they only look at the package again.
        var bruno = await LaunchAsync(site, states.Single(state => state.Person == "bruno").State);
        Assert.Equal(("resume", "page=3;seen=1,2", "3", 1), (bruno.Cmi.Entry, bruno.Cmi.SuspendData, bruno.Cmi.LessonLocation, bruno.Attempts));
        var ada = await LaunchAsync(site, states.Single(state => state.Person == "ada").State);
        Assert.Equal((string.Empty, 2), (ada.Cmi.SuspendData, ada.Attempts));
        Assert.Equal([40m, 90m], ada.AttemptScores.Select(attempt => attempt.Score));

        // What they did here stays when the move runs once more.
        Assert.All((await site.MoveAsync(source)).Where(IsHistory), entry => Assert.Equal(ImportOutcome.Unchanged, entry.Outcome));
        Assert.Equal(2, (await GetStatesAsync(site)).Single(state => state.Person == "bruno").State.Sessions);
    }

    private static bool IsHistory(ImportLedgerEntry entry)
        => entry.SourceKind == MoodleLedgerKinds.PackageHistory;

    private static string Describe(PackageRuntimeState state)
        => $"{state.Attempts} attempts, {string.Join("; ", state.AttemptScores.Select(attempt => $"{attempt.Score?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-"} {(attempt.Passed switch { true => "passed", false => "failed", _ => "open" })}"))}, from {Format(state.FirstLaunchedUtc)} to {Format(state.LastCommitUtc)}, {state.Cmi.LessonStatus} {state.Cmi.LessonLocation} {state.Cmi.SuspendData}".TrimEnd();

    private static string Format(DateTime? value)
        => value?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static async Task<PackageRuntimeState> LaunchAsync(MoodleMoveSite site, PackageRuntimeState state)
    {
        var error = await site.RunAsync(async services => (await services.GetRequiredService<PackageRuntimeService>().LaunchAsync(state.UserId, "Name", state.PackageItemId, "https://localhost", TestContext.Current.CancellationToken)).Error);

        Assert.Null(error);

        return (await GetStatesAsync(site)).Single(other => other.State.ItemId == state.ItemId).State;
    }

    private static Task<List<FoundState>> GetStatesAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var users = (await session.Query<User, UserIndex>().ListAsync(TestContext.Current.CancellationToken)).ToDictionary(user => user.UserId, user => user.UserName);
            var states = await session.Query<PackageRuntimeState, PackageRuntimeStateIndex>(collection: PackagesConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken);

            return states.Select(state => new FoundState(users[state.UserId], state)).ToList();
        });

    private sealed record FoundState(string Person, PackageRuntimeState State);
}
