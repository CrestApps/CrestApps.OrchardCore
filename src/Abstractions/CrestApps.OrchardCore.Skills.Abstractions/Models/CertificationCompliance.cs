namespace CrestApps.OrchardCore.Skills.Models;

/// <summary>
/// Whether a person meets the required certifications that apply to them, and what is missing or expiring.
/// </summary>
public sealed class CertificationCompliance
{
    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's standing under each requirement that applies to them, by requirement name.
    /// </summary>
    public IReadOnlyList<RequiredCertificationStanding> Standings { get; set; } = [];

    /// <summary>
    /// Gets whether the person meets every requirement that applies to them: none is <see cref="CertificationComplianceState.Missing"/>.
    /// A person no requirement applies to is compliant.
    /// </summary>
    public bool IsCompliant => Standings.All(standing => standing.IsCompliant);

    /// <summary>
    /// Gets the requirements the person does not meet.
    /// </summary>
    public IEnumerable<RequiredCertificationStanding> Missing => Standings.Where(standing => !standing.IsCompliant);

    /// <summary>
    /// Gets the requirements whose certificate expires soon.
    /// </summary>
    public IEnumerable<RequiredCertificationStanding> Expiring => Standings.Where(standing => standing.State == CertificationComplianceState.Expiring);

    /// <summary>
    /// Gets the requirements the person does not meet yet but still has time for.
    /// </summary>
    public IEnumerable<RequiredCertificationStanding> Due => Standings.Where(standing => standing.State == CertificationComplianceState.Due);
}

/// <summary>
/// A person's standing under one required certification.
/// </summary>
public sealed class RequiredCertificationStanding
{
    /// <summary>
    /// Gets or sets the requirement.
    /// </summary>
    public RequiredCertification Requirement { get; set; }

    /// <summary>
    /// Gets or sets the certification it requires; <see langword="null"/> when it was deleted.
    /// </summary>
    public Certification Certification { get; set; }

    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the standing.
    /// </summary>
    public CertificationComplianceState State { get; set; }

    /// <summary>
    /// Gets or sets the valid certificate that meets the requirement: of those valid today, the one that lasts longest.
    /// </summary>
    public CertificationRecord ValidRecord { get; set; }

    /// <summary>
    /// Gets or sets a certificate of the certification that waits for a check, when the person holds no valid one.
    /// </summary>
    public CertificationRecord PendingRecord { get; set; }

    /// <summary>
    /// Gets or sets the day by which the person must hold the certification, when they do not hold it;
    /// <see langword="null"/> when they hold it.
    /// </summary>
    public DateOnly? DueOn { get; set; }

    /// <summary>
    /// Gets the last day the certificate that meets the requirement is valid; <see langword="null"/> when it never
    /// expires or the person holds none.
    /// </summary>
    public DateOnly? ExpiresOn => ValidRecord?.ExpiresOn;

    /// <summary>
    /// Gets whether the standing meets the requirement today: held, expiring or still due.
    /// </summary>
    public bool IsCompliant => State != CertificationComplianceState.Missing;
}

/// <summary>
/// A person's standing under a required certification.
/// </summary>
public enum CertificationComplianceState
{
    /// <summary>
    /// The person holds a valid certificate.
    /// </summary>
    Met,

    /// <summary>
    /// The person holds a valid certificate that expires within the requirement's warning days.
    /// </summary>
    Expiring,

    /// <summary>
    /// The person holds no valid certificate but the due day has not passed.
    /// </summary>
    Due,

    /// <summary>
    /// The person holds no valid certificate and the due day has passed, or the requirement is due at once.
    /// </summary>
    Missing,
}
