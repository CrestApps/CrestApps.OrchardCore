using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// The access rules of an enrollment: access stays while any grant remains, until the latest end of its grants.
/// </summary>
public static class EnrollmentAccess
{
    /// <summary>
    /// Computes when access ends from the grants.
    /// </summary>
    /// <param name="grants">The grants.</param>
    /// <returns>The latest end, or <see langword="null"/> when a grant has no end or there is no grant.</returns>
    public static DateTime? ComputeAccessEnds(IEnumerable<EnrollmentGrant> grants)
    {
        DateTime? latest = null;

        foreach (var grant in grants ?? [])
        {
            if (grant.AccessEndsUtc is null)
            {
                return null;
            }

            if (latest is null || grant.AccessEndsUtc > latest)
            {
                latest = grant.AccessEndsUtc;
            }
        }

        return latest;
    }

    /// <summary>
    /// Tells whether an enrollment gives access now: it is active, has a grant and its access has not ended.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="utcNow">The current time, in UTC.</param>
    /// <returns><see langword="true"/> when the learner may work on the course.</returns>
    public static bool HasAccess(Enrollment enrollment, DateTime utcNow)
    {
        if (enrollment is null || enrollment.Status != EnrollmentStatus.Active || enrollment.Grants is null || enrollment.Grants.Count == 0)
        {
            return false;
        }

        return enrollment.AccessEndsUtc is null || enrollment.AccessEndsUtc > utcNow;
    }

    /// <summary>
    /// Tells whether work that started at a time (a timed quiz attempt) started while the enrollment gave access, so it may
    /// still end, and be recorded, after access ended: the enrollment is active or expired (never withdrawn, suspended or
    /// pending), was not suspended or withdrawn since the work started, has a grant, and its access had not ended when the
    /// work started.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="startedUtc">When the work started, in UTC, or <see langword="null"/> when it has no start.</param>
    /// <returns><see langword="true"/> when the work started inside the access window.</returns>
    public static bool HadAccessWhenStarted(Enrollment enrollment, DateTime? startedUtc)
    {
        if (startedUtc is not { } started
            || enrollment is null
            || enrollment.Status is not (EnrollmentStatus.Active or EnrollmentStatus.Expired)
            || enrollment.Grants is null
            || enrollment.Grants.Count == 0)
        {
            return false;
        }

        // A learner suspended or withdrawn after the work started (and since expired) lost their access while it ran:
        // the work doesn't count, as it wouldn't have had the enrollment stayed suspended or withdrawn.
        if (enrollment.History?.Any(change => change.ChangedUtc >= started && change.To is not (EnrollmentStatus.Active or EnrollmentStatus.Expired)) == true)
        {
            return false;
        }

        return enrollment.AccessEndsUtc is null || enrollment.AccessEndsUtc > started;
    }
}
