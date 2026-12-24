using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Answers whether people meet the required certifications of their roles and audiences, and what is missing or
/// expiring, so other modules can gate their features on it. A person holds a certificate themselves or through a
/// record linked to their user, such as their staff record. Days are the site's (or the user's) local days.
/// </summary>
public interface ICertificationComplianceService
{
    /// <summary>
    /// Checks a person against every enabled requirement that applies to them.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person's standing under each requirement that applies to them; compliant when none does.</returns>
    Task<CertificationCompliance> CheckAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a person against one requirement.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="requirementId">The requirement id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person's standing, or <see langword="null"/> when the requirement does not exist, is disabled or
    /// does not apply to the person.</returns>
    Task<RequiredCertificationStanding> CheckAsync(string userId, string requirementId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of the people a requirement applies to, with their standing, by state then user id.
    /// </summary>
    /// <param name="requirementId">The requirement id.</param>
    /// <param name="state">Only the people in this state, or <see langword="null"/> for everyone.</param>
    /// <param name="skip">How many people to skip.</param>
    /// <param name="take">How many people to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page.</returns>
    Task<(int Count, IReadOnlyList<RequiredCertificationStanding> Items)> PageAsync(string requirementId, CertificationComplianceState? state, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the users a requirement applies to: the users in its roles and the members of its audience.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user ids, each once.</returns>
    Task<IReadOnlyList<string>> ListCoveredUserIdsAsync(RequiredCertification requirement, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds what a person holds of a certification today.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="certificationId">The certification id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The valid certificate that lasts longest, and a certificate waiting for a check.</returns>
    Task<CertificationHolding> GetHoldingAsync(string userId, string certificationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the users who hold a certificate: the user it belongs to, or the users linked to the record it belongs to.
    /// </summary>
    /// <param name="record">The certificate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user ids, each once; empty when no user holds it.</returns>
    Task<IReadOnlyList<string>> GetHolderUserIdsAsync(CertificationRecord record, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a person holds of a certification today.
/// </summary>
/// <param name="ValidRecord">The certificate valid today that lasts longest; <see langword="null"/> when none is.</param>
/// <param name="PendingRecord">A certificate waiting for a check; <see langword="null"/> when none is.</param>
public sealed record CertificationHolding(CertificationRecord ValidRecord, CertificationRecord PendingRecord)
{
    /// <summary>
    /// Gets whether the person holds a valid certificate today.
    /// </summary>
    public bool IsHeld => ValidRecord is not null;
}
