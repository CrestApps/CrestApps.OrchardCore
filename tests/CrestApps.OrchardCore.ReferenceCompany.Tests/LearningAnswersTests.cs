namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculator says about the training a task is most likely to get wrong, worked out by hand.
/// </summary>
public sealed class LearningAnswersTests
{
    private readonly LearningAnswers _answers = new ReferenceAnswers(ReferenceTables.Load()).Learning;

    [Fact]
    public void OverdueTraining_IsOneThingForFourPeople()
        => Assert.Equal(
            ["bella-tran: req-bank-details", "paul-novak: req-fire-safety", "ruben-castillo: req-fire-safety", "samir-patel: req-first-aid"],
            _answers.OverdueByPerson.Select(entry => $"{entry.Key}: {string.Join(' ', entry.Value)}").Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("samir-patel", "req-fire-safety", "Completed")]
    [InlineData("marisol-vega", "req-fire-safety", "Exempt")]
    [InlineData("marisol-vega", "req-first-aid", "Completed")]
    [InlineData("marisol-vega", "req-interviews", "InProgress")]
    [InlineData("grace-holloway", "req-interviews", "Required")]
    [InlineData("ruben-castillo", "req-card-payments", "Required")]
    public void Training_StandsAsWorkedOutByHand(string person, string requirement, string state)
        => Assert.Equal(state, _answers.Training.Single(training => training.Person == person && training.Requirement == requirement).State);

    [Fact]
    public void CertificatesThatEndInSixtyDays_AreTwo()
        => Assert.Equal(["first-aid-marisol", "forklift-derek"], _answers.ExpiringWithin(60).Select(certificate => certificate.Key));
}
