using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Asks which certification each certificate activity and badge becomes.
/// </summary>
internal sealed class MoodleCertificateSection : IMoodleMappingSection
{
    private readonly IEnumerable<IMoodleCertificateReader> _readers;
    private readonly IEnumerable<ICertificationManager> _certifications;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCertificateSection"/> class.
    /// </summary>
    /// <param name="readers">The kinds of certificates.</param>
    /// <param name="certifications">The certifications of the site. There are none while their feature is off.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleCertificateSection(
        IEnumerable<IMoodleCertificateReader> readers,
        IEnumerable<ICertificationManager> certifications,
        IStringLocalizer<MoodleCertificateSection> stringLocalizer)
    {
        _readers = readers;
        _certifications = certifications;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "certificates";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleCertificateSection>("Certificates and badges");

    /// <inheritdoc />
    public LocalizedString Description
        => _certifications.Any()
            ? S["People keep the certificates and badges they received, with the code they were checked by. A certificate with no last day ends after the validity of the certification you choose."]
            : S["Certifications are off on this site, so certificates and badges are left out. Enable the feature 'Skills' first if you want them."];

    /// <inheritdoc />
    public int Order => 600;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (_certifications.FirstOrDefault() is not { } manager)
        {
            return [];
        }

        var questions = new List<MoodleMappingQuestion>();
        var certifications = await manager.GetEnabledAsync(cancellationToken);

        foreach (var reader in _readers.Where(reader => source.Tables.Contains(reader.TypeKind)))
        {
            var counts = await CountAsync(source, reader, cancellationToken);

            await foreach (var record in source.ReadAsync(reader.TypeKind, cancellationToken))
            {
                questions.Add(Ask(reader, record, await reader.ReadTypeAsync(source, record, cancellationToken), counts.GetValueOrDefault(record.Id), certifications));
            }
        }

        return questions;
    }

    private MoodleMappingQuestion Ask(IMoodleCertificateReader reader, MoodleRecord record, MoodleCertificateType type, int count, IReadOnlyList<Certification> certifications)
    {
        var name = MoodleCertificateTypeCarrier.GetName(record, type);
        var same = certifications.FirstOrDefault(certification => string.Equals(certification.Name, name, StringComparison.OrdinalIgnoreCase));

        return new MoodleMappingQuestion(MoodleCertificateAnswers.For(reader.TypeKind, record.Id), name)
        {
            Detail = reader.TypeKind == MoodleTables.Badges
                ? S["A badge. A course backup doesn't say who received it."]
                : S["A certificate. To keep giving it here, add the certification to a certification path after the run."],
            Count = count,
            Options =
            [
                new MoodleMappingOption(MoodleCertificateAnswers.New, S["Make a certification of it"]),
                .. certifications.Select(certification => new MoodleMappingOption(certification.ItemId, S["Use '{0}'", certification.Name])),
                new MoodleMappingOption(MoodleCertificateAnswers.None, S["Leave it out"]),
            ],
            Suggestion = same is not null ? same.ItemId : count > 0 ? MoodleCertificateAnswers.New : MoodleCertificateAnswers.None,
        };
    }

    private static async Task<Dictionary<string, int>> CountAsync(IMoodleRecordSource source, IMoodleCertificateReader reader, CancellationToken cancellationToken)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        if (!source.Tables.Contains(reader.IssueKind))
        {
            return counts;
        }

        await foreach (var record in source.ReadAsync(reader.IssueKind, cancellationToken))
        {
            if ((await reader.ReadIssueAsync(source, record, cancellationToken)).TypeId is { Length: > 0 } id)
            {
                counts[id] = counts.GetValueOrDefault(id) + 1;
            }
        }

        return counts;
    }
}
