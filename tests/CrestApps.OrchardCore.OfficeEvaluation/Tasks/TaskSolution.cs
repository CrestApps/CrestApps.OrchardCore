using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// A way through a task, written down as calls, which tests the graders without a model.
/// </summary>
/// <param name="Name">What is special about it.</param>
/// <param name="Steps">The calls, in order.</param>
/// <param name="Answer">What the person is told at the end.</param>
/// <param name="Finding">For a wrong solution, what the graders have to find.</param>
public sealed record TaskSolution(string Name, IReadOnlyList<ScriptedStep> Steps, string Answer, FindingKind? Finding = null);
