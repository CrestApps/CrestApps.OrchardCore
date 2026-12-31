using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A migration that hands its data work to <c>ShellScope.AddDeferredTask</c> gets one attempt at it: the task runs after
/// the migration is recorded, a failure is only logged, a restart in the middle loses the rest, and nothing runs it again.
/// Work of any size belongs in a resumable step (<c>IResumableStep</c>), which the migration asks for in its own
/// transaction and the background runs until it is done.
/// <para>
/// A task that does nothing but run a step the same migration asks for is no offender: the pending step is what runs the
/// work again when the task is lost. <c>CountrySeedMigrations</c> starts its step that way.
/// </para>
/// <para>
/// The migrations that deferred work when the ratchet was set are listed with their number of calls, which may only
/// shrink. Those that remain are mostly small and quick, such as granting a role one permission.
/// </para>
/// </summary>
public sealed partial class MigrationDeferredTaskRatchetTests
{
    private static readonly Lazy<Dictionary<string, int>> _actual = new(ScanSources);

    [Fact]
    public void NoMigration_DefersWorkToATask()
    {
        Ratchet.AssertNothingAdded(
            _actual.Value,
            _known,
            "These migrations call ShellScope.AddDeferredTask, or call it more often than they did.",
            "Ask for a resumable step instead: register it with AddResumableStep<T>() and request it with ResumableSteps.RequestAtActivationAsync(name), which starts it before the site answers (docs/engineering/building-blocks.md). A task that only runs a step the migration also asks for doesn't count.");
    }

    [Fact]
    public void EveryListedMigration_StillDefersWork()
    {
        Ratchet.AssertNothingStale(_actual.Value, _known, $"{nameof(MigrationDeferredTaskRatchetTests)}.{nameof(_known)}");
    }

    [Theory]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "ShellScope.AddDeferredTask(scope => RunAsync(scope));", 1)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "ShellScope\n    .AddDeferredTask(RunAsync);\nShellScope.AddDeferredTask(RunAsync);", 2)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "// ShellScope.AddDeferredTask(RunAsync);", 0)]
    [InlineData("src/Core/M/Emails/OutboxMigrations.cs", "internal sealed class OutboxMigrations : DataMigration { void A() => ShellScope.AddDeferredTask(RunAsync); }", 1)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "await _steps.RequestAsync(ShopStep.StepName);\nShellScope.AddDeferredTask(scope => ShopStep.RunNowAsync(scope.ServiceProvider));", 0)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "ShellScope.AddDeferredTask(scope => ShopStep.RunNowAsync(scope.ServiceProvider));", 1)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "await _steps.RequestAsync(OtherStep.StepName);\nShellScope.AddDeferredTask(scope => ShopStep.RunNowAsync(scope.ServiceProvider));", 1)]
    [InlineData("src/Modules/M/Migrations/ShopMigrations.cs", "await _steps.RequestAsync(ShopStep.StepName);\nShellScope.AddDeferredTask(scope => RunAsync(scope));", 1)]
    [InlineData("src/Modules/M/Handlers/ShopHandler.cs", "ShellScope.AddDeferredTask(RunAsync);", 0)]
    public void Count_FindsTheCallsOfMigrations(string path, string source, int expected)
    {
        // Act
        var actual = Count(path, source);

        // Assert
        Assert.Equal(expected, actual);
    }

    private static Dictionary<string, int> ScanSources()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var migrations = 0;

        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            if (!IsMigration(file.RelativePath, source))
            {
                continue;
            }

            migrations++;

            if (Count(file.RelativePath, source) is > 0 and var count)
            {
                result[file.RelativePath] = count;
            }
        }

        Assert.True(migrations > 200, $"Only {migrations} migrations were scanned; the scan no longer matches the repository layout.");

        return result;
    }

    private static int Count(string path, string source)
    {
        if (!IsMigration(path, source))
        {
            return 0;
        }

        var code = CSharpSourceMask.Comments(source);

        return DeferredTask().Count(code) - StepStart().Matches(code).Count(start => AsksFor(code, start.Groups["step"].Value));
    }

    private static bool AsksFor(string code, string step)
        => StepRequest().Matches(code).Any(request => request.Groups["step"].Value == step);

    // A migration's helpers sit beside it in the Migrations folder; a few migrations are elsewhere.
    private static bool IsMigration(string path, string source)
        => path.Contains("/Migrations/", StringComparison.Ordinal) || source.Contains(": DataMigration", StringComparison.Ordinal);

    [GeneratedRegex(@"\bShellScope\s*\.\s*AddDeferredTask\s*\(")]
    private static partial Regex DeferredTask();

    // A task that does nothing but run a step: ShellScope.AddDeferredTask(scope => ShopStep.RunNowAsync(scope.ServiceProvider))
    [GeneratedRegex(@"\bShellScope\s*\.\s*AddDeferredTask\s*\(\s*(?<scope>\w+)\s*=>\s*(?<step>\w+)\s*\.\s*RunNowAsync\s*\(\s*\k<scope>\s*\.\s*ServiceProvider\s*\)\s*\)")]
    private static partial Regex StepStart();

    [GeneratedRegex(@"\.\s*Request(?:AtActivation)?Async\s*\(\s*(?<step>\w+)\s*\.\s*StepName\b")]
    private static partial Regex StepRequest();
}
