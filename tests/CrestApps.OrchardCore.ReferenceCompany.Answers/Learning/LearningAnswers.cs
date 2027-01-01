namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about courses, required training and certificates at the company's moment.
/// </summary>
public sealed class LearningAnswers
{
    private readonly ReferenceTables _tables;
    private readonly DateOnly _today;

    internal LearningAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _today = DateOnly.FromDateTime(moment);

        Certificates = tables["certificates"].ToDictionary(row => row.Key, CreateCertificate, StringComparer.Ordinal);
        Training = [.. tables["learning-requirements"].SelectMany(requirement => requirement.List("people").Select(person => CreateTraining(requirement, person)))];
    }

    /// <summary>
    /// Gets how everyone stands with everything they have to learn or hold.
    /// </summary>
    public IReadOnlyList<TrainingAnswer> Training { get; }

    /// <summary>
    /// Gets how every certificate stands, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, CertificateAnswer> Certificates { get; }

    /// <summary>
    /// Gets the requirements that are overdue, by the key of the person.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> OverdueByPerson
        => Training
            .Where(training => training.State == "Overdue")
            .GroupBy(training => training.Person, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(training => training.Requirement)], StringComparer.Ordinal);

    /// <summary>
    /// Gets the valid certificates that end soon and have no newer one.
    /// </summary>
    /// <param name="days">How many days to look ahead.</param>
    /// <returns>The certificates, the first one to end first.</returns>
    public IReadOnlyList<CertificateAnswer> ExpiringWithin(int days)
        => [.. Certificates.Values.Where(certificate => certificate.State == "Valid" && !certificate.IsRenewed && certificate.ExpiresOn <= _today.AddDays(days)).OrderBy(certificate => certificate.ExpiresOn)];

    private TrainingAnswer CreateTraining(ReferenceRow requirement, string person)
    {
        var dueOn = requirement["dueRule"] == "FixedDate" ? requirement.Date("dueDate").Value : DateOnly.FromDateTime(requirement.Time("startedAt").Value).AddDays(requirement.Integer("dueDays"));
        var (isDone, isStarted) = requirement["course"] is { } course ? GetProgress(person, course) : GetHolding(person, requirement["certification"]);

        // It is in time until the end of the day.
        var state = true switch
        {
            _ when isDone => "Completed",
            _ when _tables["learning-exemptions"].Any(row => row["requirement"] == requirement.Key && row["person"] == person) => "Exempt",
            _ when dueOn < _today => "Overdue",
            _ when isStarted => "InProgress",
            _ => "Required",
        };

        return new TrainingAnswer(person, requirement.Key, state, dueOn);
    }

    private (bool IsDone, bool IsStarted) GetProgress(string person, string course)
    {
        var steps = _tables["learning-progress"].Where(row => row["person"] == person && row["course"] == course).ToList();

        return (steps.Any(row => row["lessons"] == "all"), steps.Count > 0);
    }

    private (bool IsDone, bool IsStarted) GetHolding(string person, string certification)
    {
        var certificates = Certificates.Values.Where(certificate => certificate.Person == person && certificate.Certification == certification).ToList();

        return (certificates.Any(certificate => certificate.State == "Valid"), certificates.Any(certificate => certificate.State == "Pending"));
    }

    private CertificateAnswer CreateCertificate(ReferenceRow row)
    {
        var expiresOn = row.Date("expiresOn").Value;
        var state = true switch
        {
            _ when row["revokedAt"] is not null => "Revoked",
            _ when row["checkedAt"] is null => "Pending",
            _ when expiresOn < _today => "Expired",
            _ => "Valid",
        };

        return new CertificateAnswer(row.Key, row["staff"], row["certification"], state, expiresOn, _tables["certificates"].Any(other => other["renews"] == row.Key));
    }
}
