using System.Reflection;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Moq;
using OrchardCore.Infrastructure;
using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Orchard Core's own texts don't say what they are for. The screen or service that sends them does, so a sign-in code
/// isn't held back at three in the morning.
/// </summary>
public sealed class OrchardTextPurposeTests
{
    [Fact]
    public async Task SignInCodes_AreSecurityCodes()
    {
        // Act
        var byRoute = await GetPurposeAsync(new EndpointNameMetadata("SmsAuthenticatorSendCode"));
        var byScreen = await GetPurposeAsync(Controller("OrchardCore.Users", "OrchardCore.Users.Controllers.SmsAuthenticatorController"));

        // Assert
        Assert.Equal((ConsentPurposes.SecurityCode, OrchardTextSources.SignIn), byRoute);
        Assert.Equal((ConsentPurposes.SecurityCode, OrchardTextSources.SignIn), byScreen);
    }

    [Fact]
    public async Task TheTestOfTheSmsSettings_IsTransactional()
    {
        // Act
        var purpose = await GetPurposeAsync(Controller("OrchardCore.Sms", "OrchardCore.Sms.Controllers.AdminController"));

        // Assert
        Assert.Equal((ConsentPurposes.Transactional, OrchardTextSources.Test), purpose);
    }

    [Fact]
    public async Task EveryOtherRequest_ClaimsNoPurpose()
    {
        // Act
        var purpose = await GetPurposeAsync(new EndpointNameMetadata("AnotherRoute"));
        var withoutEndpoint = await GetPurposeAsync();

        // Assert
        Assert.Equal((null, null), purpose);
        Assert.Equal((null, null), withoutEndpoint);
        Assert.Null(OutboundPurposeScope.CurrentPurpose);
    }

    [Fact]
    public async Task Notifications_AreTransactional()
    {
        // Arrange
        (string, string) seen = default;
        var inner = new Mock<INotificationMethodProvider>();
        inner
            .Setup(provider => provider.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => seen = (OutboundPurposeScope.CurrentPurpose, OutboundPurposeScope.CurrentSourceKey))
            .ReturnsAsync(Result.Success());

        // Act
        await new PurposeNotificationMethodProvider(inner.Object).SendAsync(new object(), Mock.Of<INotificationMessage>(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((ConsentPurposes.Transactional, OrchardTextSources.Notification), seen);
        Assert.Null(OutboundPurposeScope.CurrentPurpose);
    }

    // The names are Orchard Core's own types, so an update that renames one fails here and not at a sign-in at night.
    private static ControllerActionDescriptor Controller(string assembly, string typeName)
        => new() { ControllerTypeInfo = Assembly.Load(assembly).GetType(typeName, throwOnError: true).GetTypeInfo() };

    private static async Task<(string Purpose, string SourceKey)> GetPurposeAsync(object metadata = null)
    {
        (string, string) seen = default;
        var context = new DefaultHttpContext();

        if (metadata is not null)
        {
            context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(metadata), "test"));
        }

        await new OrchardTextPurposeMiddleware(_ =>
        {
            seen = (OutboundPurposeScope.CurrentPurpose, OutboundPurposeScope.CurrentSourceKey);

            return Task.CompletedTask;
        }).InvokeAsync(context);

        return seen;
    }
}
