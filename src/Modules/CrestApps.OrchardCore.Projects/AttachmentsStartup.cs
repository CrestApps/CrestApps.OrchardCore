using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Lets files be attached to projects when Attachments is on.
/// </summary>
[RequireFeatures(AttachmentsConstants.Features.Attachments)]
public sealed class AttachmentsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAttachmentAccessProvider<ProjectAttachmentAccess>();
    }
}
