using CrestApps.OrchardCore.Learning.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Surveys.Drivers;

/// <summary>
/// Shows on the page of an enrollment what is scheduled and was sent about it, such as its evaluations.
/// </summary>
internal sealed class EnrollmentFollowUpsDisplayDriver : DisplayDriver<Enrollment>
{
    /// <inheritdoc />
    public override IDisplayResult Display(Enrollment enrollment, BuildDisplayContext context)
        => View("EnrollmentFollowUps", enrollment).Location(LearningConstants.EnrollmentDetailDisplayType, "Content:10");
}
