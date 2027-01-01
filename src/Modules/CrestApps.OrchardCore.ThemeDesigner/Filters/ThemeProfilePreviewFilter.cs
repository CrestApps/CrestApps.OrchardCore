using System.Text.Encodings.Web;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Filters;

/// <summary>
/// Shows a small bar on the pages a designer sees with the profile they preview, with links to open the profile and to
/// stop the preview. It goes with the page's scripts, which every theme outputs, so it shows whatever the profile does
/// to the layout.
/// </summary>
internal sealed class ThemeProfilePreviewFilter : IAsyncResultFilter
{
    private readonly IThemeProfileContext _profileContext;
    private readonly IResourceManager _resourceManager;
    private readonly IAntiforgery _antiforgery;
    private readonly LinkGenerator _linkGenerator;
    private readonly HtmlEncoder _htmlEncoder;

    internal readonly IStringLocalizer S;

    public ThemeProfilePreviewFilter(
        IThemeProfileContext profileContext,
        IResourceManager resourceManager,
        IAntiforgery antiforgery,
        LinkGenerator linkGenerator,
        HtmlEncoder htmlEncoder,
        IStringLocalizer<ThemeProfilePreviewFilter> stringLocalizer)
    {
        _profileContext = profileContext;
        _resourceManager = resourceManager;
        _antiforgery = antiforgery;
        _linkGenerator = linkGenerator;
        _htmlEncoder = htmlEncoder;
        S = stringLocalizer;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult or PageResult &&
            await _profileContext.GetActiveAsync() is { IsPreview: true } profile &&
            (!AdminAttribute.IsApplied(context.HttpContext) || ChangesTheAdmin(profile.Content)))
        {
            var httpContext = context.HttpContext;
            var openUrl = _linkGenerator.GetPathByAction(httpContext, "Index", "ThemeProfileItems", new { area = ThemeDesignerFeatures.ThemeDesigner, profileId = profile.ProfileId });
            var previewUrl = _linkGenerator.GetPathByAction(httpContext, "Preview", "ThemeDesigner", new { area = ThemeDesignerFeatures.ThemeDesigner });
            var returnUrl = httpContext.Request.PathBase + httpContext.Request.Path + httpContext.Request.QueryString;
            var token = _antiforgery.GetAndStoreTokens(httpContext);

            var html = $$"""
                <style>
                    [data-appearance-preview-bar]{position:fixed;left:1rem;bottom:1rem;z-index:2147483000;display:flex;align-items:center;gap:.75rem;padding:.5rem .75rem;border-radius:.5rem;background:#1f2937;color:#f9fafb;font:500 13px/1.4 system-ui,-apple-system,'Segoe UI',sans-serif;box-shadow:0 4px 16px rgba(0,0,0,.25);}
                    [data-appearance-preview-bar] form{margin:0;padding:0;}
                    [data-appearance-preview-bar] :is(a,button){display:inline;margin:0;padding:.25rem;border:0;border-radius:.25rem;background:none;box-shadow:none;color:#93c5fd;font:inherit;letter-spacing:normal;text-transform:none;text-decoration:underline;cursor:pointer;}
                    [data-appearance-preview-bar] :is(a,button):focus-visible{outline:2px solid #f9fafb;outline-offset:2px;}
                </style>
                <div role="status" data-appearance-preview-bar>
                    <span>{{Encode(S["Previewing the profile '{0}'", profile.Name])}}</span>
                    <a href="{{Encode(openUrl)}}">{{Encode(S["Open"])}}</a>
                    <form method="post" action="{{Encode(previewUrl)}}">
                        <input type="hidden" name="{{Encode(token.FormFieldName)}}" value="{{Encode(token.RequestToken)}}" />
                        <input type="hidden" name="returnUrl" value="{{Encode(returnUrl)}}" />
                        <button type="submit">{{Encode(S["Stop preview"])}}</button>
                    </form>
                </div>
                """;

            _resourceManager.RegisterFootScript(new HtmlString(html));
        }

        await next();
    }

    // The admin shows the profile's admin templates, and its resources offered to the admin; the rest of the profile
    // only changes the front end, so admin pages don't announce it.
    internal static bool ChangesTheAdmin(ThemeProfileContent content)
        => content.Items.Any(item => item.Kind == ThemeProfileItemKinds.AdminTemplate ||
            (ThemeProfileItemKinds.IsResource(item.Kind) &&
                (item.Hidden || item.Resource?.Target is SiteResourceTarget.Admin or SiteResourceTarget.Everywhere)));

    private string Encode(string value)
        => _htmlEncoder.Encode(value ?? string.Empty);
}
