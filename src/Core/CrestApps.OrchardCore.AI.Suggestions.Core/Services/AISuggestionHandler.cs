using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Core.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Services;

/// <summary>
/// Stamps suggestions and checks them: a kind, a record and a user.
/// </summary>
internal sealed class AISuggestionHandler : AuditedCatalogEntryHandlerBase<AISuggestion>
{
    internal readonly IStringLocalizer S;

    public AISuggestionHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<AISuggestionHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<AISuggestion> context, CancellationToken cancellationToken = default)
    {
        var suggestion = context.Model;

        suggestion.Kind = suggestion.Kind?.Trim();

        if (string.IsNullOrEmpty(suggestion.Kind))
        {
            context.Result.Fail(new ValidationResult(S["A suggestion needs a kind."], [nameof(AISuggestion.Kind)]));
        }

        if (suggestion.Subject.IsEmpty)
        {
            context.Result.Fail(new ValidationResult(S["A suggestion needs the record it is about."], [nameof(AISuggestion.Subject)]));
        }

        if (string.IsNullOrEmpty(suggestion.UserId))
        {
            context.Result.Fail(new ValidationResult(S["A suggestion needs the user it was written for."], [nameof(AISuggestion.UserId)]));
        }

        if (suggestion.Confidence is < 0 or > 1)
        {
            context.Result.Fail(new ValidationResult(S["A confidence is between 0 and 1."], [nameof(AISuggestion.Confidence)]));
        }

        return Task.CompletedTask;
    }
}
