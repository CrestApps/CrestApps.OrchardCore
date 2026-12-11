using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Registers content parts that the generic content tool must not change.
/// </summary>
public static class AIContentPartGuardServiceCollectionExtensions
{
    /// <summary>
    /// Tells the generic content tool (<c>createOrUpdateContentItem</c>) not to change a content part, and which tools
    /// change it instead. The tool refuses a change to the part with the reason and the tool names, and still saves an
    /// item whose payload leaves the part out or sends it unchanged. Call it from the module that owns the part, in the
    /// startup that registers those tools.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="partName">The technical name of the part, such as <c>CoursePart</c>.</param>
    /// <param name="reason">Why the content tool must not change the part, in plain words, such as "the course
    /// editor checks who may change the course's staff and enrollment".</param>
    /// <param name="toolNames">The tools that change the part instead, such as <c>saveCourseSettings</c> and
    /// <c>setCourseStaff</c>.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAIContentPartGuard(this IServiceCollection services, string partName, string reason, params string[] toolNames)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(partName);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        services.Configure<AIContentPartGuardOptions>(options => options.Guard(partName, reason, toolNames));

        return services;
    }
}
