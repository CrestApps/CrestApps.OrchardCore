using System.Security.Claims;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Waivers.Drivers;

/// <summary>
/// The text of a waiver document and its published versions. Saving a changed text publishes it as the next version.
/// </summary>
internal sealed class WaiverDocumentTextDisplayDriver : DisplayDriver<WaiverDocument>
{
    private static readonly LocalizationSource _textSource = LocalizationSource.Create<WaiverDocumentTextDisplayDriver>("Text");
    private static readonly LocalizationSource _versionsSource = LocalizationSource.Create<WaiverDocumentTextDisplayDriver>("Versions");

    private readonly IHtmlSanitizerService _sanitizer;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public WaiverDocumentTextDisplayDriver(
        IHtmlSanitizerService sanitizer,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<WaiverDocumentTextDisplayDriver> stringLocalizer)
    {
        _sanitizer = sanitizer;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(WaiverDocument document, BuildEditorContext context)
    {
        var results = new List<IDisplayResult>
        {
            Initialize<WaiverDocumentTextViewModel>("WaiverDocumentText_Edit", model => Populate(model, document))
                .Location(l => l.Zone("Content", "1").Card(_textSource, "30")),
        };

        if (document.Versions is { Count: > 0 })
        {
            results.Add(Initialize<WaiverDocumentTextViewModel>("WaiverDocumentVersions_Edit", model => Populate(model, document))
                .Location(l => l.Zone("Content", "1").Card(_versionsSource, "40")));
        }

        return Combine(results);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(WaiverDocument document, UpdateEditorContext context)
    {
        var model = new WaiverDocumentTextViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var body = string.IsNullOrWhiteSpace(model.Body) ? null : _sanitizer.Sanitize(model.Body);

        WaiverDocumentVersions.Publish(
            document,
            body,
            model.RequiresResign,
            model.ChangeNote,
            _clock.UtcNow,
            _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier));

        return Edit(document, context);
    }

    private static void Populate(WaiverDocumentTextViewModel model, WaiverDocument document)
    {
        var current = document.GetCurrentVersion();

        model.Body = current?.Body;
        model.NextVersionNumber = (current?.Number ?? 0) + 1;
        model.Versions = document.Versions?.Reverse().ToArray() ?? [];
    }
}
