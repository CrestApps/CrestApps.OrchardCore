using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// The editor of the audit settings.
/// </summary>
public class SeoAuditSettingsViewModel
{
    public bool AuditOnPublish { get; set; }

    public int ReauditDays { get; set; }

    public int PagesPerRun { get; set; }

    public string[] ContentTypes { get; set; } = [];

    public string[] EnabledChecks { get; set; } = [];

    public int MinimumWords { get; set; }

    public int MinimumCornerstoneWords { get; set; }

    public int MaximumSectionWords { get; set; }

    public int MinimumReadingEase { get; set; }

    [BindNever]
    public IList<SelectListItem> AvailableContentTypes { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> AvailableChecks { get; set; } = [];
}
