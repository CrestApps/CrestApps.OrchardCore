namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tells whether what is rendered is for one designer only: a page with the profile they preview, or the marked copy of a
/// page the previewer reads. No cache may keep it for visitors, or give the designer what it keeps for them.
/// </summary>
internal sealed class ThemePrivateRendering
{
    private readonly ThemeShapeTrace _trace;
    private readonly IThemeProfileContext _profileContext;

    public ThemePrivateRendering(
        ThemeShapeTrace trace,
        IThemeProfileContext profileContext)
    {
        _trace = trace;
        _profileContext = profileContext;
    }

    /// <summary>
    /// Gets the answer for code that can't wait for it, or <see langword="null"/> when nothing has asked for it yet.
    /// </summary>
    public bool? Known { get; private set; }

    /// <summary>
    /// Gets whether what is rendered is for one designer only.
    /// </summary>
    public async ValueTask<bool> IsPrivateAsync()
    {
        Known ??= await _trace.GetIdAsync() is not null || await _profileContext.GetActiveAsync() is { IsPreview: true };

        return Known.Value;
    }
}
