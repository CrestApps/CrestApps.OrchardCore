using CrestApps.OrchardCore.Consent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// Says what the texts of Orchard Core's own pages are for: a sign-in code, the code that confirms a phone number, and
/// the test text of the SMS settings. Their code calls the SMS service, which has no place for a purpose.
/// </summary>
public sealed class OrchardTextPurposeMiddleware
{
    private const string SendCodeRouteName = "SmsAuthenticatorSendCode";
    private const string SmsAuthenticatorController = "OrchardCore.Users.Controllers.SmsAuthenticatorController";
    private const string SmsSettingsController = "OrchardCore.Sms.Controllers.AdminController";

    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardTextPurposeMiddleware"/> class.
    /// </summary>
    /// <param name="next">The rest of the pipeline.</param>
    public OrchardTextPurposeMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Runs the rest of the request, inside a scope when the page is one of those.
    /// </summary>
    /// <param name="context">The request.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (GetPurpose(context.GetEndpoint()) is not { } text)
        {
            await _next(context);

            return;
        }

        using (OutboundPurposeScope.Begin(text.Purpose, text.SourceKey))
        {
            await _next(context);
        }
    }

    private static (string Purpose, string SourceKey)? GetPurpose(Endpoint endpoint)
    {
        if (endpoint is null)
        {
            return null;
        }

        if (string.Equals(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName, SendCodeRouteName, StringComparison.Ordinal))
        {
            return (ConsentPurposes.SecurityCode, OrchardTextSources.SignIn);
        }

        return endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.FullName switch
        {
            SmsAuthenticatorController => (ConsentPurposes.SecurityCode, OrchardTextSources.SignIn),
            SmsSettingsController => (ConsentPurposes.Transactional, OrchardTextSources.Test),
            _ => null,
        };
    }
}
