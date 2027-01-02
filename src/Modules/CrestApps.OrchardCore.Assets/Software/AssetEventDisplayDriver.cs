using OrchardCore.Workflows.Display;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Shows an Assets event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AssetEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AssetEventActivity
{
}
