using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Puts what the rules say about one number in words for the pages that show it.
/// </summary>
public sealed class OutboundNumberAnswers
{
    private readonly OutboundRuleNames _names;
    private readonly OutboundFactTexts _factTexts;
    private readonly IOutboundDecisionDescriber _describer;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundNumberAnswers"/> class.
    /// </summary>
    /// <param name="names">Names numbers.</param>
    /// <param name="factTexts">Describes what was known.</param>
    /// <param name="describer">Describes reasons.</param>
    public OutboundNumberAnswers(
        OutboundRuleNames names,
        OutboundFactTexts factTexts,
        IOutboundDecisionDescriber describer)
    {
        _names = names;
        _factTexts = factTexts;
        _describer = describer;
    }

    /// <summary>
    /// Describes an answer.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="result">What the rules say.</param>
    public async Task<OutboundNumberAnswerViewModel> CreateAsync(PhoneNumber number, OutboundNumberCheckResult result)
        => new()
        {
            Number = _names.DescribeNumber(number),
            Reason = result.Decision.IsAllowed ? null : _describer.DescribeReason(result.Decision.ReasonCode),
            FirstAllowedUtc = result.FirstAllowedUtc,
            TimeZoneIds = OutboundContactTimes.GetTimeZoneIds(result.Decision.Facts),
            Results = new OutboundDecisionResultsViewModel
            {
                Decision = result.Decision,
                Facts = await _factTexts.DescribeAsync(result.Decision.Facts),
            },
        };
}
