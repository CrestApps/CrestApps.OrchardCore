using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Learning.Services;
using System.Globalization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// Turns the history of a person with a package into the state the package has here: the last attempt as the package left
/// it, and the result of each attempt.
/// </summary>
internal static class MoodlePackageStates
{
    private const string Suspend = "suspend";

    /// <summary>
    /// Builds the state.
    /// </summary>
    /// <param name="history">The history, from <see cref="MoodlePackageTracks"/>.</param>
    /// <param name="package">The package in Moodle, with its parts.</param>
    /// <param name="part">The package here.</param>
    /// <returns>The state, without who it belongs to, and how the person goes on.</returns>
    public static (PackageRuntimeState State, MoodlePackageContinuation Continuation) Build(MoodleRecord history, MoodleRecord package, LearningPackagePart part)
    {
        var attempts = history.Children.GroupBy(child => child.GetNumber(MoodlePackageTracks.Attempt)).OrderBy(group => group.Key).Select(group => group.ToList()).ToList();
        var is2004 = PackagesConstants.Standards.IsScorm2004(part.Standard);
        var launched = GetLaunched(attempts[^1], package);
        var last = Read(launched, is2004, part);
        var state = new PackageRuntimeState
        {
            PackageTitle = part.Title,
            PackageFileId = part.PackageFileId,
            Standard = part.Standard,
            Sessions = attempts.Count,
            Attempts = attempts.Count,
            FirstLaunchedUtc = attempts[0].Min(GetStart),
            LastLaunchedUtc = attempts[^1].Max(GetStart),
            LastCommitUtc = attempts[^1].Max(GetTime),
            AttemptScores = [.. attempts.Select((attempt, index) => GetScore(attempt, index + 1, package, is2004, part))],
        };

        if (is2004)
        {
            state.Cmi2004 = last.Cmi2004;
        }
        else
        {
            state.Cmi = last.Cmi;
        }

        return (state, Continue(state, launched, package, part, is2004));
    }

    // An attempt that is not finished goes on where it was. A finished one doesn't: the next begins at the start.
    private static MoodlePackageContinuation Continue(PackageRuntimeState state, MoodleRecord launched, MoodleRecord package, LearningPackagePart part, bool is2004)
    {
        var score = state.AttemptScores[^1];
        var isFinished = score.Completed || score.Passed is not null;
        var hasPlace = is2004
            ? !string.IsNullOrEmpty(state.Cmi2004.SuspendData) || !string.IsNullOrEmpty(state.Cmi2004.Location)
            : !string.IsNullOrEmpty(state.Cmi.SuspendData) || !string.IsNullOrEmpty(state.Cmi.LessonLocation);
        var goesOn = !isFinished && hasPlace && IsSamePackage(launched, package, part);

        if (isFinished)
        {
            state.LastFinishedUtc = state.LastCommitUtc;
        }

        if (is2004)
        {
            state.Cmi2004.Exit = goesOn ? Suspend : string.Empty;
            state.Cmi2004.SuspendData = goesOn ? state.Cmi2004.SuspendData : null;
            state.Cmi2004.Location = goesOn ? state.Cmi2004.Location : null;
        }
        else
        {
            state.Cmi.Exit = goesOn ? Suspend : string.Empty;
            state.Cmi.SuspendData = goesOn ? state.Cmi.SuspendData : string.Empty;
            state.Cmi.LessonLocation = goesOn ? state.Cmi.LessonLocation : string.Empty;
        }

        return isFinished ? MoodlePackageContinuation.Finished
            : goesOn ? MoodlePackageContinuation.GoesOn
            : MoodlePackageContinuation.BeginsAnew;
    }

    // The package is packed anew when it is imported, so its file can't be compared. What a package wrote down belongs to
    // the manifest and the part it was opened with.
    private static bool IsSamePackage(MoodleRecord launched, MoodleRecord package, LearningPackagePart part)
    {
        var sco = package?.Children.FirstOrDefault(sco => sco.Id == launched.Get(MoodlePackageTracks.Sco));

        return sco is not null &&
            string.Equals(sco.Get("manifest"), part.ManifestIdentifier, StringComparison.Ordinal) &&
            string.Equals(sco.Get("identifier"), part.LaunchItemIdentifier, StringComparison.Ordinal);
    }

    // The part that opens first is the one that runs here.
    private static MoodleRecord GetLaunched(List<MoodleRecord> attempt, MoodleRecord package)
        => attempt.Find(part => part.Get(MoodlePackageTracks.Sco) == package?.Get("launch")) ?? attempt.MaxBy(part => part.GetNumber(MoodlePackageTracks.Time));

    private static PackageAttemptScore GetScore(List<MoodleRecord> attempt, int number, MoodleRecord package, bool is2004, LearningPackagePart part)
    {
        var results = attempt.Select(sco => Read(sco, is2004, part).Result).ToList();
        var parts = Math.Max(package?.Children.Count(sco => sco.Get("scormtype") == "sco") ?? 0, 1);

        if (parts == 1 && results.Count == 1)
        {
            return new PackageAttemptScore { Number = number, Score = results[0].Score, Passed = results[0].Passed, Completed = results[0].ReportedComplete };
        }

        var scores = results.Where(result => result.Score is not null).Select(result => result.Score.Value).ToList();
        var completed = results.Count(result => result.ReportedComplete);
        decimal? score = package?.Get("grademethod") switch
        {
            // Moodle: 0 counts the finished parts, 2 is the average and 3 the sum.
            "0" => 100m * completed / parts,
            "2" when scores.Count > 0 => scores.Average(),
            "3" when scores.Count > 0 => scores.Sum(),
            _ => scores.Count > 0 ? scores.Max() : null,
        };

        return new PackageAttemptScore
        {
            Number = number,
            Score = score is { } points ? Math.Round(Math.Clamp(points, 0, 100), 2, MidpointRounding.AwayFromZero) : null,
            Passed = results.Exists(result => result.Passed == false) ? false : results.Exists(result => result.Passed == true) ? true : null,
            Completed = completed >= parts,
        };
    }

    private static (Scorm12Cmi Cmi, Scorm2004Cmi Cmi2004, CourseItemResult Result) Read(MoodleRecord attempt, bool is2004, LearningPackagePart part)
    {
        if (is2004)
        {
            var cmi2004 = MoodlePackageValues.ReadScorm2004(attempt, part.Standard == PackagesConstants.Standards.Scorm2004ThirdEdition ? 3 : 4);

            return (null, cmi2004, PackageResultMapper.Map(cmi2004, null, 1));
        }

        var cmi = MoodlePackageValues.ReadScorm12(attempt);

        return (cmi, null, PackageResultMapper.Map(cmi, null, 1));
    }

    // Newer versions of Moodle write down when an attempt began; otherwise its first value tells it best.
    private static DateTime? GetStart(MoodleRecord attempt)
        => long.TryParse(attempt.Get("x.start.time"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTime.UnixEpoch.AddSeconds(seconds)
            : GetTime(attempt);

    private static DateTime? GetTime(MoodleRecord attempt)
        => attempt.GetTimeUtc(MoodlePackageTracks.Time);
}
