using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Learning.Moodle.Quiet;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Email;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Sms;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Keeps everything that tells people about changes quiet while a move runs. It decorates whatever the other features
/// registered, so it comes after them.
/// </summary>
[Feature(MoodleConstants.MoveFeature)]
public sealed class QuietWorkStartup : StartupBase
{
    /// <inheritdoc />
    public override int Order
        => ServiceDecorators.Order;

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IEmailService>(services, (serviceProvider, inner) => ActivatorUtilities.CreateInstance<QuietEmailService>(serviceProvider, inner));
        ServiceDecorators.Decorate<ISmsService>(services, (serviceProvider, inner) => ActivatorUtilities.CreateInstance<QuietSmsService>(serviceProvider, inner));
        ServiceDecorators.Decorate<INotificationService>(services, (_, inner) => new QuietNotificationService(inner));
        ServiceDecorators.Decorate<IWorkflowManager>(services, (_, inner) => new QuietWorkflowManager(inner));
    }
}
