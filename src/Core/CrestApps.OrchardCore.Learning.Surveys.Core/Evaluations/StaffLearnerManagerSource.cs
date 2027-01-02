using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// The manager on the learner's staff record, while both work for the business.
/// </summary>
public sealed class StaffLearnerManagerSource : ILearnerManagerSource
{
    private readonly IStaffMemberManager _staff;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffLearnerManagerSource"/> class.
    /// </summary>
    /// <param name="staff">The staff records.</param>
    /// <param name="clock">The clock.</param>
    public StaffLearnerManagerSource(
        IStaffMemberManager staff,
        IClock clock)
    {
        _staff = staff;
        _clock = clock;
    }

    /// <inheritdoc />
    public async Task<string> FindManagerIdAsync(string learnerId, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow);

        if (await _staff.FindByUserIdAsync(learnerId, cancellationToken) is not { ManagerId.Length: > 0 } member
            || !member.IsEmployedOn(today))
        {
            return null;
        }

        var manager = await _staff.FindByIdAsync(member.ManagerId, cancellationToken);

        return string.IsNullOrEmpty(manager?.UserId) || manager.UserId == learnerId || !manager.IsEmployedOn(today)
            ? null
            : manager.UserId;
    }
}
