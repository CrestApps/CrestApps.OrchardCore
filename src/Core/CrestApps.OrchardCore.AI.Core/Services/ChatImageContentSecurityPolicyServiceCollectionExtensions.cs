using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Implementation;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Registers the <see cref="ChatImageContentSecurityPolicy"/>.
/// </summary>
public static class ChatImageContentSecurityPolicyServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="ChatImageContentSecurityPolicyOptions"/> to its section (<c>CrestApps_AI:Chat:ContentSecurityPolicy</c>,
    /// read by the module that calls this, so its configuration schema describes it), allows the tenant's media CDN without
    /// it being listed, and sends the header from
    /// <see cref="ChatImageContentSecurityPolicyShapeEvents"/> when a shape that renders chat is displayed. Each chat module
    /// names its shapes in <see cref="ChatImageContentSecurityPolicyShapeOptions"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="section">The <c>CrestApps_AI:Chat:ContentSecurityPolicy</c> section of the tenant's configuration.</param>
    /// <param name="mediaCdnBaseUrl">The tenant's media CDN (<c>OrchardCore_Media:CdnBaseUrl</c>), if any.</param>
    public static IServiceCollection AddChatImageContentSecurityPolicy(this IServiceCollection services, IConfiguration section, string mediaCdnBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(section);

        services.Configure<ChatImageContentSecurityPolicyOptions>(section);
        services.Configure<ChatImageContentSecurityPolicyOptions>(options => options.MediaCdnBaseUrl ??= mediaCdnBaseUrl);
        services.AddSingleton<ChatImageContentSecurityPolicy>();
        services.AddScoped<IShapeDisplayEvents, ChatImageContentSecurityPolicyShapeEvents>();

        return services;
    }
}
