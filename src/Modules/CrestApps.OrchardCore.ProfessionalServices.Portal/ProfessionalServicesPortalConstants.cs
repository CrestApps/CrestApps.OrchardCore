namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// The names the professional services portal uses.
/// </summary>
public static partial class ProfessionalServicesPortalConstants
{
    /// <summary>
    /// The Professional Services Portal feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.ProfessionalServices.Portal";

    /// <summary>
    /// The Knowledge Base feature, whose help center is a section of the portal. The Knowledge Base has no abstractions
    /// project to hold its constant, and a module never uses a type of another module's assembly.
    /// </summary>
    public const string KnowledgeBaseFeature = "CrestApps.OrchardCore.KnowledgeBase";

    /// <summary>
    /// The rate-limit group of the portal administrators' posts, per signed-in user.
    /// </summary>
    public const string RateLimitGroup = "professional-services-portal";
}