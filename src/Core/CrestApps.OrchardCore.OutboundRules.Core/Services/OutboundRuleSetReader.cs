using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Reads rule data files into a rule set, and refuses data that contradicts itself: a wrong rule set must never reach a
/// site, so every problem is found by a test that reads the files.
/// </summary>
public static class OutboundRuleSetReader
{
    private const string JurisdictionsFileName = "jurisdictions.json";

    private static readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    // A later version may have dropped a value, which changes nothing about what was written.
    private static readonly JsonSerializerOptions _writtenOptions = new(_serializerOptions)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    private static readonly JsonSerializerOptions _hashOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly Dictionary<string, Type> _parameterTypes = new(StringComparer.Ordinal)
    {
        [OutboundRuleFamilies.Hours] = typeof(HoursParameters),
        [OutboundRuleFamilies.Frequency] = typeof(FrequencyParameters),
        [OutboundRuleFamilies.Consent] = typeof(ConsentParameters),
        [OutboundRuleFamilies.Revocation] = typeof(RevocationParameters),
        [OutboundRuleFamilies.Registry] = typeof(RegistryParameters),
        [OutboundRuleFamilies.Abandonment] = typeof(AbandonmentParameters),
        [OutboundRuleFamilies.Voice] = typeof(VoiceParameters),
        [OutboundRuleFamilies.Recording] = typeof(RecordingParameters),
        [OutboundRuleFamilies.MessageContent] = typeof(MessageContentParameters),
        [OutboundRuleFamilies.CallerId] = typeof(CallerIdParameters),
        [OutboundRuleFamilies.Registration] = typeof(RegistrationParameters),
        [OutboundRuleFamilies.ReassignedNumber] = typeof(ReassignedNumberParameters),
        [OutboundRuleFamilies.RequestedCallback] = typeof(RequestedCallbackParameters),
    };

    /// <summary>
    /// Gets the families rule data can be about.
    /// </summary>
    public static IReadOnlyCollection<string> Families => _parameterTypes.Keys;

    /// <summary>
    /// Reads the files.
    /// </summary>
    /// <param name="files">The content of each file by its path, such as <c>US-FL/us-fl-hours.json</c>.</param>
    /// <returns>The rule set, whose version is the hash of its content.</returns>
    /// <exception cref="OutboundRuleDataException">A file is malformed or contradicts another.</exception>
    public static OutboundRuleSet Read(IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var problems = new List<string>();
        var definitions = new List<OutboundRuleDefinition>();
        var jurisdictions = new List<OutboundJurisdiction>();

        foreach (var (path, content) in files.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            try
            {
                if (Path.GetFileName(path) == JurisdictionsFileName)
                {
                    jurisdictions.AddRange(JsonSerializer.Deserialize<OutboundJurisdiction[]>(content, _serializerOptions));
                }
                else
                {
                    var definition = JsonSerializer.Deserialize<OutboundRuleDefinition>(content, _serializerOptions);
                    problems.AddRange(ValidatePath(path, definition));
                    definitions.Add(definition);
                }
            }
            catch (JsonException exception)
            {
                problems.Add($"{path}: {exception.Message}");
            }
        }

        problems.AddRange(Validate(definitions, jurisdictions));

        if (problems.Count > 0)
        {
            throw new OutboundRuleDataException(problems);
        }

        foreach (var jurisdiction in jurisdictions)
        {
            jurisdiction.Hash = ComputeJurisdictionHash(jurisdiction);
        }

        foreach (var definition in definitions)
        {
            definition.Hash = ComputeRuleHash(definition, jurisdictions.Find(jurisdiction => jurisdiction.Code == definition.Jurisdiction));
        }

        return new OutboundRuleSet(ComputeVersion(files), definitions, jurisdictions);
    }

    /// <summary>
    /// Writes rules down as they are, for decisions that are checked again later.
    /// </summary>
    /// <param name="ruleSet">The rules.</param>
    public static string Write(OutboundRuleSet ruleSet)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);

        return JsonSerializer.Serialize(new RuleSetContent(ruleSet.Definitions, ruleSet.Jurisdictions), _serializerOptions);
    }

    /// <summary>
    /// Reads rules that were written down. They were checked when they came into force, so they aren't held to what is
    /// asked of new rules.
    /// </summary>
    /// <param name="version">The version they had.</param>
    /// <param name="content">What <see cref="Write"/> gave.</param>
    public static OutboundRuleSet ReadWritten(string version, string content)
    {
        var written = JsonSerializer.Deserialize<RuleSetContent>(content, _writtenOptions);

        return new OutboundRuleSet(version, written.Definitions, written.Jurisdictions);
    }

    private static IEnumerable<string> ValidatePath(string path, OutboundRuleDefinition definition)
    {
        if (Path.GetFileNameWithoutExtension(path) != definition.Id)
        {
            yield return $"{path}: the file is named after another id than '{definition.Id}'.";
        }

        if (Path.GetFileName(Path.GetDirectoryName(path)) != definition.Jurisdiction)
        {
            yield return $"{path}: the folder is another place than '{definition.Jurisdiction}'.";
        }
    }

    private static IEnumerable<string> Validate(List<OutboundRuleDefinition> definitions, List<OutboundJurisdiction> jurisdictions)
    {
        foreach (var code in jurisdictions.GroupBy(jurisdiction => jurisdiction.Code, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            yield return $"The place '{code.Key}' is listed more than once.";
        }

        var places = jurisdictions.ToLookup(jurisdiction => jurisdiction.Code, StringComparer.Ordinal);

        foreach (var problem in jurisdictions.SelectMany(jurisdiction => ValidateJurisdiction(jurisdiction, definitions)))
        {
            yield return problem;
        }

        foreach (var id in definitions.GroupBy(definition => definition.Id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
        {
            yield return $"The rule '{id.Key}' is defined more than once.";
        }

        foreach (var definition in definitions)
        {
            if (!places.Contains(definition.Jurisdiction ?? string.Empty))
            {
                yield return $"{definition.Id}: the place '{definition.Jurisdiction}' isn't listed in {JurisdictionsFileName}.";
            }

            foreach (var problem in ValidateDefinition(definition))
            {
                yield return $"{definition.Id}: {problem}";
            }
        }
    }

    private static IEnumerable<string> ValidateJurisdiction(OutboundJurisdiction jurisdiction, List<OutboundRuleDefinition> definitions)
    {
        if (string.IsNullOrEmpty(jurisdiction.Code) || string.IsNullOrEmpty(jurisdiction.Name))
        {
            yield return $"The place '{jurisdiction.Code}' needs a code and a name.";

            yield break;
        }

        if (jurisdiction.TimeZoneIds.Length == 0)
        {
            yield return $"{jurisdiction.Code}: a place needs its time zones.";
        }

        foreach (var timeZoneId in jurisdiction.TimeZoneIds.Where(timeZoneId => !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _)))
        {
            yield return $"{jurisdiction.Code}: '{timeZoneId}' isn't a time zone.";
        }

        var hasRules = definitions.Any(definition => definition.Jurisdiction == jurisdiction.Code);

        if (hasRules && jurisdiction.Coverage != OutboundJurisdictionCoverage.Researched)
        {
            yield return $"{jurisdiction.Code}: a place with rules is {nameof(OutboundJurisdictionCoverage.Researched)}.";
        }

        if (jurisdiction.Coverage == OutboundJurisdictionCoverage.CountryOnly && jurisdiction.Sources.Length == 0)
        {
            yield return $"{jurisdiction.Code}: '{nameof(OutboundJurisdictionCoverage.CountryOnly)}' needs a source.";
        }

        if (jurisdiction.Coverage == OutboundJurisdictionCoverage.CountryOnly && jurisdiction.Review is null)
        {
            yield return $"{jurisdiction.Code}: '{nameof(OutboundJurisdictionCoverage.CountryOnly)}' needs a review.";
        }

        foreach (var problem in ValidateSources(jurisdiction.Sources).Concat(ValidateReview(jurisdiction.Review)))
        {
            yield return $"{jurisdiction.Code}: {problem}";
        }

        foreach (var holiday in jurisdiction.Holidays)
        {
            var isFixed = holiday.Month is >= 1 and <= 12 && holiday.Day is >= 1 and <= 31;
            var isComputed = holiday.Month is >= 1 and <= 12 && holiday.Weekday is not null && holiday.Occurrence is -1 or (>= 1 and <= 5);
            var kinds = (isFixed ? 1 : 0) + (isComputed ? 1 : 0) + (holiday.DaysFromEaster is not null ? 1 : 0) + (holiday.Dates.Length > 0 ? 1 : 0);

            if (string.IsNullOrEmpty(holiday.Name) || kinds != 1)
            {
                yield return $"{jurisdiction.Code}: the holiday '{holiday.Name}' has to be one fixed day, one computed day, a day from Easter, or a list of dates.";
            }
        }
    }

    private static IEnumerable<string> ValidateDefinition(OutboundRuleDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Statement))
        {
            yield return "it doesn't say what the rule is.";
        }

        if (definition.Sources.Length == 0)
        {
            yield return "it names no source.";
        }

        foreach (var problem in ValidateSources(definition.Sources).Concat(ValidateReview(definition.Review)))
        {
            yield return problem;
        }

        if (string.IsNullOrEmpty(definition.Family) || !_parameterTypes.TryGetValue(definition.Family, out var parameterType))
        {
            yield return $"'{definition.Family}' isn't a family of rule data.";

            yield break;
        }

        if (definition.Versions.Length == 0)
        {
            yield return "it has no version.";
        }

        OutboundRuleVersion previous = null;

        foreach (var version in definition.Versions)
        {
            if (version.EffectiveFrom == default)
            {
                yield return "a version needs the day it takes effect.";
            }

            if (version.EffectiveTo < version.EffectiveFrom)
            {
                yield return $"the version of {version.EffectiveFrom:yyyy-MM-dd} ends before it begins.";
            }

            if (previous is not null)
            {
                if (previous.EffectiveTo is null || previous.EffectiveTo.Value >= version.EffectiveFrom)
                {
                    yield return $"the version of {version.EffectiveFrom:yyyy-MM-dd} overlaps the one before it.";
                }
                else if (previous.EffectiveTo.Value.AddDays(1) != version.EffectiveFrom)
                {
                    yield return $"there is a gap before the version of {version.EffectiveFrom:yyyy-MM-dd}.";
                }
            }

            var problem = ValidateParameters(version, parameterType);

            if (problem is not null)
            {
                yield return $"the version of {version.EffectiveFrom:yyyy-MM-dd}: {problem}";
            }

            previous = version;
        }
    }

    private static IEnumerable<string> ValidateSources(OutboundRuleSource[] sources)
    {
        foreach (var source in sources)
        {
            if (string.IsNullOrWhiteSpace(source.Instrument) ||
                !Uri.TryCreate(source.Url, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps)
            {
                yield return "a source needs its instrument and a web address.";
            }

            if (source.ReadOn == default)
            {
                yield return "a source needs the day it was read.";
            }
        }
    }

    private static IEnumerable<string> ValidateReview(OutboundRuleReview review)
    {
        if (review is null)
        {
            yield break;
        }

        if (review.ReviewDue == default)
        {
            yield return "it needs the day to review it again.";
        }

        if (review.Status == OutboundReviewStatus.Expired)
        {
            yield return "a review isn't written down as expired: its date says so.";
        }

        if (review.Status == OutboundReviewStatus.Reviewed &&
            (string.IsNullOrWhiteSpace(review.Reviewer) || review.ReviewedOn is null || string.IsNullOrWhiteSpace(review.Reference)))
        {
            yield return "a reviewed rule names who reviewed it, when, and the reference of the review.";
        }
    }

    private static string ValidateParameters(OutboundRuleVersion version, Type parameterType)
    {
        object parameters;

        try
        {
            parameters = typeof(OutboundRuleVersion)
                .GetMethod(nameof(OutboundRuleVersion.GetParameters))
                .MakeGenericMethod(parameterType)
                .Invoke(version, null);
        }
        catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is JsonException inner)
        {
            return inner.Message;
        }

        return parameters switch
        {
            HoursParameters hours when hours.Windows.Length == 0 || hours.Windows.Any(window => window.Days.Length == 0 || window.Closes <= window.Opens)
                => "the hours need days, and close after they open.",
            FrequencyParameters { MaximumAttempts: <= 0 } or FrequencyParameters { WindowHours: <= 0 or > 24 * 31 }
                => "the attempts and their hours are between one and a month.",
            RegistryParameters { Registry: null or "" } or RegistryParameters { MaximumCopyDays: <= 0 }
                => "the registry and the age of its copy are needed.",
            AbandonmentParameters { MaximumPercent: <= 0 or > 100 } or AbandonmentParameters { PerCalendarMonth: false, WindowDays: <= 0 or > 366 }
                => "the share and the days it is measured over are needed.",
            RequestedCallbackParameters { MaximumDays: <= 0 }
                => "the days a request counts are needed.",
            ReassignedNumberParameters { MaximumAnswerDays: <= 0 }
                => "the days an answer counts are needed.",
            RegistrationParameters { LastKnownHours: < 0 }
                => "the hours the last answer counts can't be negative.",
            null => "it has no values.",
            _ => null,
        };
    }

    private static string ComputeJurisdictionHash(OutboundJurisdiction jurisdiction)
        => ComputeHash(JsonSerializer.Serialize(
            new
            {
                jurisdiction.Code,
                jurisdiction.Coverage,
                jurisdiction.TimeZoneIds,
                jurisdiction.Languages,
                jurisdiction.Holidays,
                jurisdiction.HolidaysKnownUntil,
            },
            _hashOptions));

    private static string ComputeRuleHash(OutboundRuleDefinition definition, OutboundJurisdiction jurisdiction)
        => ComputeHash(JsonSerializer.Serialize(
            new
            {
                definition.Id,
                definition.Jurisdiction,
                definition.Family,
                definition.Statement,
                definition.AppliesTo,
                Versions = definition.Versions.Select(version => new
                {
                    version.EffectiveFrom,
                    version.EffectiveTo,
                    version.Overridable,
                    version.Parameters,
                }),

                // Which days a rule closes is part of it, so a review of the rule is a review of the holidays too.
                Holidays = definition.Family == OutboundRuleFamilies.Hours ? jurisdiction.Holidays : null,
                HolidaysKnownUntil = definition.Family == OutboundRuleFamilies.Hours ? jurisdiction.HolidaysKnownUntil : null,
            },
            _hashOptions));

    private static string ComputeVersion(IReadOnlyDictionary<string, string> files)
    {
        var builder = new StringBuilder();

        foreach (var (path, content) in files.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            // A checkout may change line endings, which changes no rule.
            builder.Append(path).Append('\n').Append(content.ReplaceLineEndings("\n")).Append('\n');
        }

        return ComputeHash(builder.ToString());
    }

    private static string ComputeHash(string value)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];

    private sealed record RuleSetContent(
        IReadOnlyList<OutboundRuleDefinition> Definitions,
        IReadOnlyList<OutboundJurisdiction> Jurisdictions);
}
