using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Certifications.AITools;

/// <summary>
/// The base of the Certifications AI tools: it finds a certification path by its id, its certification's id or its
/// certification's name, and an enrollment by its id or number.
/// </summary>
internal abstract class CertificationToolBase : LearningToolBase
{
    /// <summary>
    /// Finds a certification path and its certification.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="text">The path id, the certification id or the certification name.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The path (or <see langword="null"/>) and the certification (or <see langword="null"/>).</returns>
    protected static async Task<(CertificationPath Path, Certification Certification)> FindPathAsync(IServiceProvider services, string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        var paths = services.GetRequiredService<ICertificationPathService>();
        var certifications = services.GetRequiredService<ICertificationManager>();

        if (await paths.FindByIdAsync(text, cancellationToken) is { } byId)
        {
            return (byId, await certifications.FindByIdAsync(byId.CertificationId, cancellationToken));
        }

        var certification = await certifications.FindByIdAsync(text, cancellationToken)
            ?? await certifications.FindByNameAsync(text, cancellationToken);

        if (certification is null)
        {
            return (null, null);
        }

        return (await paths.FindByCertificationAsync(certification.ItemId, cancellationToken), certification);
    }

    /// <summary>
    /// Finds an enrollment by its id or its number.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="idOrNumber">The id or number.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    protected static async Task<Enrollment> FindEnrollmentAsync(IServiceProvider services, string idOrNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idOrNumber))
        {
            return null;
        }

        var store = services.GetRequiredService<IEnrollmentStore>();

        if (await store.FindByIdAsync(idOrNumber, cancellationToken) is { } enrollment)
        {
            return enrollment;
        }

        var (_, items) = await store.PageAsync(new EnrollmentQuery { Number = idOrNumber }, 1, 1, cancellationToken);

        return items.Count > 0 ? items[0] : null;
    }

    /// <summary>
    /// Writes a day as yyyy-MM-dd.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    protected static string Day(DateOnly? day)
        => day?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
