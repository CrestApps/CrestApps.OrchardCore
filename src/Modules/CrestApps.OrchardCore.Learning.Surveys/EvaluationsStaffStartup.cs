using CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;
using CrestApps.OrchardCore.Staff;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Surveys;

/// <summary>
/// Finds a learner's manager on their staff record, when Staff is on.
/// </summary>
[Feature(LearningSurveysConstants.EvaluationsFeature)]
[RequireFeatures(StaffConstants.Features.Staff)]
public sealed class EvaluationsStaffStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.TryAddEnumerable(ServiceDescriptor.Scoped<ILearnerManagerSource, StaffLearnerManagerSource>());
}
