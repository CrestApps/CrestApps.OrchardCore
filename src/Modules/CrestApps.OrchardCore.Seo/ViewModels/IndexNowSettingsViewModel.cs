using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// The editor of the IndexNow settings.
/// </summary>
public class IndexNowSettingsViewModel
{
    public bool Enabled { get; set; }

    public string Key { get; set; }

    public bool NewKey { get; set; }

    public string Endpoint { get; set; }

    [BindNever]
    public IReadOnlyList<string> Endpoints { get; set; } = [];

    [BindNever]
    public string KeyFileUrl { get; set; }

    [BindNever]
    public bool PublicSite { get; set; }
}
