namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How the reference company is set up.
/// </summary>
public sealed class ReferenceCompanyOptions
{
    /// <summary>
    /// The public pack.
    /// </summary>
    public const string DefaultPack = "default";

    /// <summary>
    /// The company's time zone.
    /// </summary>
    public const string TimeZone = "America/Chicago";

    /// <summary>
    /// The company's name.
    /// </summary>
    public const string CompanyName = "Harbor & Pine Supply";

    /// <summary>
    /// The moment everything is as the tables say: Monday 7 December 2026 at 9 in the morning in Austin. November is ready to
    /// bill, and the pay period of 22 November to 5 December has just ended.
    /// </summary>
    public static readonly DateTime DefaultMoment = new(2026, 12, 7, 9, 0, 0);

    /// <summary>
    /// Gets or sets the pack: the name of one in the repository, or the full path of a folder.
    /// </summary>
    public string Pack { get; set; } = DefaultPack;

    /// <summary>
    /// Gets or sets the moment the site's clock shows when the company is set up, in the company's time zone. It can't be
    /// earlier than <see cref="DefaultMoment"/>: the tables tell everything that happened until then.
    /// </summary>
    public DateTime Moment { get; set; } = DefaultMoment;

    /// <summary>
    /// Gets or sets the layers to set up, by the names in <see cref="ReferenceLayers"/>. Empty means every layer.
    /// </summary>
    public IReadOnlyList<string> Layers { get; set; } = [];
}
