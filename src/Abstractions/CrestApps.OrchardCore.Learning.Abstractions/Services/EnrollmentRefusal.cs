using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Why an <see cref="IEnrollmentGuard"/> lets nobody else in.
/// </summary>
/// <param name="LearnerMessage">What the person who wants to learn or to buy reads. It names no plan and no number.</param>
/// <param name="StaffMessage">What staff read, with what they can do about it.</param>
public sealed record EnrollmentRefusal(LocalizedString LearnerMessage, LocalizedString StaffMessage);
