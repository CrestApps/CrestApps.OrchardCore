namespace CrestApps.OrchardCore.Learning.Programs.Models;

/// <summary>
/// A person a run of a required learning rule would change something for.
/// </summary>
/// <param name="UserId">The person's user id.</param>
/// <param name="DueUtc">When the learning is due, or <see langword="null"/>.</param>
/// <param name="Standing">How far the person is already.</param>
public sealed record RequiredLearningRunPerson(string UserId, DateTime? DueUtc, RequiredLearningRunStanding Standing);
