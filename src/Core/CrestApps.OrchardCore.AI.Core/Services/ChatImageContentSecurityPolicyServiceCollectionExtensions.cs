using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Registers the <see cref="ChatImageContentSecurityPolicy"/>.
/// </summary>
public static class ChatImageContentSecurityPolicyServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="ChatImageContentSecurityPolicyOptions"/> to <c>CrestApps_AI:Chat:ContentSecurityPolicy</c>, allows
    /// the tenant's media CDN (<c>OrchardCore_Media:CdnBaseUrl</c>) without it being listed, and sends the header from
    /// <see cref="ChatImageContentSecurityPolicyShapeEvents"/> when a shape that renders chat is displayed. Each chat module
    /// names its shapes in <see cref="ChatImageContentSecurityPolicyShapeOptions"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="shellConfiguration">The tenant's configuration, which the host's operator controls.</param>
    public static IServiceCollection AddChatImageContentSecurityPolicy(this IServiceCollection services, IShellConfiguration shellConfiguration)
    {
        ArgumentNullException.ThrowIfNull(shellConfiguration);

        services.Configure<ChatImageContentSecurityPolicyOptions>(shellConfiguration.GetSection(ChatImageContentSecurityPolicyOptions.SectionName));
        services.Configure<ChatImageContentSecurityPolicyOptions>(options => options.MediaCdnBaseUrl ??= shellConfiguration["OrchardCore_Media:CdnBaseUrl"]);
        services.AddSingleton<ChatImageContentSecurityPolicy>();
        services.AddScoped<IShapeDisplayEvents, ChatImageContentSecurityPolicyShapeEvents>();

        return services;
    }
}
