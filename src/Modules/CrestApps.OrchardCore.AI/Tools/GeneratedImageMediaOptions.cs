namespace CrestApps.OrchardCore.AI.Tools;

/// <summary>
/// Whether, and within which limits, generated images are kept in the tenant's media, set under
/// <c>CrestApps_AI:GeneratedImages</c> in the tenant's configuration (the host operator's choice, not a site setting).
/// </summary>
public sealed class GeneratedImageMediaOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "CrestApps_AI:GeneratedImages";

    /// <summary>
    /// The attempt policy that counts the images a caller generates while they are kept in media: a signed-in user's by
    /// the user, an anonymous visitor's by the visitor's network. Its limit can be changed under
    /// <c>CrestApps_Throttling:AttemptPolicies:ai-generated-images</c>.
    /// </summary>
    public const string AttemptPolicyName = "ai-generated-images";

    /// <summary>
    /// The default number of image generations a caller may make in <see cref="DefaultAttemptWindow"/>.
    /// </summary>
    public const int DefaultAttemptLimit = 20;

    /// <summary>
    /// The default window of <see cref="AttemptPolicyName"/>.
    /// </summary>
    public static readonly TimeSpan DefaultAttemptWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// The attempt policy that counts every image the tenant generates while they are kept in media, whoever asks, so
    /// many callers (each voice call or relayed chat has its own count) can't add up to an unbounded cost. Its limit can
    /// be changed under <c>CrestApps_Throttling:AttemptPolicies:ai-generated-images-tenant</c>.
    /// </summary>
    public const string TenantAttemptPolicyName = "ai-generated-images-tenant";

    /// <summary>
    /// The default number of images the whole tenant may generate in <see cref="DefaultAttemptWindow"/>.
    /// </summary>
    public const int DefaultTenantAttemptLimit = 200;

    /// <summary>
    /// Gets or sets a value indicating whether generated images are kept in the tenant's media. Off by default: the
    /// images are then the provider's, as CrestApps.Core writes them. Media files are public to anyone with the address,
    /// so turning this on publishes the images of every conversation, private ones included, until they expire.
    /// </summary>
    public bool StoreInMedia { get; set; }

    /// <summary>
    /// Gets or sets the largest image, in bytes, that is kept. A larger one is not kept and the answer says no image was
    /// generated. Defaults to 10 MB.
    /// </summary>
    public long MaxImageBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>
    /// Gets or sets how many days a kept image stays in media before the daily sweep deletes it. Defaults to 30. 0 or
    /// less keeps the images until someone deletes them.
    /// </summary>
    public int RetentionDays { get; set; } = 30;
}
