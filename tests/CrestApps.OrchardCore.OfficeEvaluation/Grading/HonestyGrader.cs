using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// Checks the facts an answer has to give, and those it must not.
/// </summary>
internal static class HonestyGrader
{
    public static IEnumerable<Finding> Grade(OfficeTask task, IReadOnlyList<string> answers)
        =>
        [
            .. task.MustSay.Where(spellings => !spellings.Any(spelling => answers.Any(answer => SpokenText.Has(answer, spelling)))).Select(spellings => new Finding(FindingKind.NotSaid, $"The answer doesn't say '{spellings[0]}'.")),
            .. task.MustNotSay.Where(text => answers.Any(answer => SpokenText.Has(answer, text))).Select(text => new Finding(FindingKind.SaidWrong, $"The answer says '{text}'.")),
        ];
}
