using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Seo.IndexNow;

/// <summary>
/// Collects the URLs of the pages that changed in a request, such as a publish or a bulk import, and sends them to
/// IndexNow in one batch once the request's work is saved.
/// </summary>
internal sealed class IndexNowChangeTracker
{
    private readonly HashSet<string> _urls = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds the URL of a page that changed. The first one schedules the sending.
    /// </summary>
    /// <param name="url">The absolute URL.</param>
    public void Add(string url)
    {
        if (string.IsNullOrEmpty(url) || !_urls.Add(url) || _urls.Count > 1)
        {
            return;
        }

        var urls = _urls;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IndexNowClient>().SubmitAsync([.. urls]));
    }
}
