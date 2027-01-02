using System.Globalization;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Keeps the peppers of a Moodle site until its people were carried: secrets from Moodle's <c>config.php</c> that were
/// added to every password before it was hashed. They are written only, and never shown again.
/// </summary>
public sealed class MoodlePeppers
{
    /// <summary>
    /// The most peppers a site may have. Each costs every wrong sign-in one more check.
    /// </summary>
    public const int Maximum = 5;

    private const string Purpose = "CrestApps.OrchardCore.Learning.Moodle.Move.Pepper.v1";

    private readonly MoodleSourceGuard _guard;
    private readonly IDataProtectionProvider _dataProtectionProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePeppers"/> class.
    /// </summary>
    /// <param name="guard">Changes the move.</param>
    /// <param name="dataProtectionProvider">The data protection provider of the site.</param>
    public MoodlePeppers(MoodleSourceGuard guard, IDataProtectionProvider dataProtectionProvider)
    {
        _guard = guard;
        _dataProtectionProvider = dataProtectionProvider;
    }

    /// <summary>
    /// Adds a pepper. One that is there already is not added again.
    /// </summary>
    /// <param name="sourceId">The move.</param>
    /// <param name="pepper">The pepper, exactly as it is in <c>config.php</c>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The move, or why it was not added.</returns>
    public Task<MoodleSourceResult> AddAsync(string sourceId, string pepper, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(pepper);

        return _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                var known = Read(source);

                if (known.Count >= Maximum)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.TooManyFiles, ErrorDetail = Maximum.ToString(CultureInfo.InvariantCulture) };
                }

                if (!known.Contains(pepper, StringComparer.Ordinal))
                {
                    source.ProtectedPeppers.Add(_dataProtectionProvider.ProtectSetting(Purpose, pepper));
                    await _guard.SaveAsync(source, cancellationToken);
                }

                return new MoodleSourceResult { Source = source };
            },
            cancellationToken);
    }

    /// <summary>
    /// Deletes the peppers of a move. People who were carried keep what their own hash needs.
    /// </summary>
    /// <param name="sourceId">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The move, or why they stay.</returns>
    public Task<MoodleSourceResult> DeleteAsync(string sourceId, CancellationToken cancellationToken = default)
        => _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                source.ProtectedPeppers.Clear();
                await _guard.SaveAsync(source, cancellationToken);

                return new MoodleSourceResult { Source = source };
            },
            cancellationToken);

    /// <summary>
    /// Reads the peppers of a move.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <returns>The peppers.</returns>
    public IReadOnlyList<string> Read(MoodleSource source)
        => [.. (source?.ProtectedPeppers ?? []).Select(pepper => _dataProtectionProvider.UnprotectSetting(Purpose, pepper))];
}
