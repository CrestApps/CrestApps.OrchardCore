using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Limits;

/// <summary>
/// Lets nobody new enroll once the learners of the plan are used for the month. The limit is approximate: a person counts from
/// their first activity, not from the enrollment, so people who were enrolled before the limit was reached can go over it.
/// </summary>
internal sealed class LearnerLimitGuard : IEnrollmentGuard
{
    private readonly ISiteLimitService _limits;
    private readonly LearnerUsageMeter _meter;

    internal readonly IStringLocalizer S;

    public LearnerLimitGuard(ISiteLimitService limits, LearnerUsageMeter meter, IStringLocalizer<LearnerLimitGuard> stringLocalizer)
    {
        _limits = limits;
        _meter = meter;
        S = stringLocalizer;
    }

    public async Task<EnrollmentRefusal> CheckAsync(string userId, CancellationToken cancellationToken = default)
    {
        // Nothing is held, because an enrollment alone counts nobody.
        var check = await _limits.CheckAsync(LearningLimitKinds.Learners, 0, cancellationToken);

        return check.IsAllowed || await _meter.IsCountedAsync(userId, cancellationToken)
            ? null
            : new EnrollmentRefusal(
                S["Nobody new can enroll right now. Try again next month, or ask the people who run this site."],
                S.Plural(
                    (int)Math.Min(check.Usage.Limit ?? 0, int.MaxValue),
                    "The plan of this site has 1 learner a month, and that place is used. People who already learn this month can still be enrolled. See 'Settings' > 'Plan and usage'.",
                    "The plan of this site has {0} learners a month, and all are used. People who already learn this month can still be enrolled. See 'Settings' > 'Plan and usage'."));
    }
}
