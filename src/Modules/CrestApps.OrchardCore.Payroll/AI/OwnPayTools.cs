using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>Limits self-service requests to the staff member linked to the confirmed account.</summary>
public abstract class OwnPayTool : PayrollAIToolBase
{
    /// <inheritdoc/>
    protected sealed override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, PayrollPermissions.ViewOwnPay))
        {
            return "You may not see your pay.";
        }

        var id = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(id) || await services.GetRequiredService<IStaffDirectory>().FindByUserIdAsync(id, cancellationToken) is not { } me
            || string.IsNullOrEmpty(me.ItemId))
        {
            return "Your account isn't linked to a staff member.";
        }

        return await ExecuteAsync(me.ItemId, user, arguments, services, cancellationToken);
    }

    /// <summary>Runs the request for the caller's staff record.</summary>
    protected abstract Task<object> ExecuteAsync(string staffId, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken);
}

/// <summary>Lists issued statements and drafts currently open for review.</summary>
public sealed class ListMyPayStatementsTool : OwnPayTool
{
    /// <summary>The tool name.</summary>
    public const string ToolName = "listMyPayStatements";

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Lists your issued pay statements and any upcoming statements you can review.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema { get; } = Schema("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    protected override async Task<object> ExecuteAsync(string staffId, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var draft = nameof(PayStatementStatus.Draft);
        var issued = await services.GetRequiredService<PayStatementStore>().ListAsync(index => index.StaffMemberId == staffId && index.Status != draft, cancellationToken);
        var reviews = services.GetService<PayStatementReviewService>();
        var open = reviews is null ? [] : await reviews.ListOpenAsync(staffId, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            statements = issued.OrderByDescending(item => item.PayDate).ThenByDescending(item => item.Number, StringComparer.Ordinal)
                .Select(item => new { item.Number, payDate = Day(item.PayDate), employer = item.Snapshot?.EmployerName, item.Currency, item.Net, status = item.Status.ToString() }),
            toReview = open.Select(item => new { id = item.Statement.ItemId, payDate = Day(item.Statement.PayDate), item.Statement.Currency, item.Statement.Net }),
        }, JsonOptions);
    }
}

/// <summary>Records the caller's response to a draft currently open for review.</summary>
public sealed class ReviewMyPayStatementTool : OwnPayTool
{
    /// <summary>The tool name.</summary>
    public const string ToolName = "reviewMyPayStatement";

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Confirms your coming pay or sends payroll a question. Use an id from listMyPayStatements and the person's explicit answer.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"id":{"type":"string"},"confirmed":{"type":"boolean"},"note":{"type":"string","maxLength":1000}},
         "required":["id","confirmed"],"additionalProperties":false}
        """);

    /// <inheritdoc/>
    protected override async Task<object> ExecuteAsync(string staffId, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "id");
        var note = Read(arguments, "note");

        if (id is null || !bool.TryParse(Read(arguments, "confirmed"), out var confirmed) || (!confirmed && note is null))
        {
            return "Nothing was recorded. Give the statement id and confirm the pay or include your question.";
        }

        if (services.GetService<PayStatementReviewService>() is not { } reviews
            || (await reviews.ListOpenAsync(staffId, cancellationToken)).FirstOrDefault(item => item.Statement.ItemId == id).Statement is not { } statement)
        {
            return "Nothing was recorded. That statement is not open for your review.";
        }

        var result = await reviews.ReviewAsync(statement, user, confirmed, note, cancellationToken);

        return result.Succeeded ? "Your response was recorded." : string.Join(" ", result.Errors);
    }
}

/// <summary>Lists the caller's filed tax forms without exposing identifiers or tax details.</summary>
public sealed class ListMyTaxFormsTool : OwnPayTool
{
    /// <summary>The tool name.</summary>
    public const string ToolName = "listMyTaxForms";

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Lists your filed payroll tax forms by year. Open My Pay to download them.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema { get; } = Schema("""{"type":"object","properties":{"year":{"type":"integer"}},"additionalProperties":false}""");

    /// <inheritdoc/>
    protected override async Task<object> ExecuteAsync(string staffId, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var filter = Read(arguments, "year");
        var year = 0;

        if (filter is not null && (!int.TryParse(filter, out year) || year is < 1 or > 9999))
        {
            return "Give a valid tax year.";
        }

        if (services.GetService<IPayrollFilingManager>() is not { } filings)
        {
            return "Payroll filings are unavailable.";
        }

        var profiles = await services.GetRequiredService<IPayProfileManager>().ListByStaffMemberAsync(staffId, cancellationToken);
        var employers = profiles.Select(profile => profile.EmployerId).Distinct(StringComparer.Ordinal).ToArray();

        if (employers.Length == 0)
        {
            return "[]";
        }

        var forms = await filings.ListByEmployersAsync([.. employers], cancellationToken);

        return JsonSerializer.Serialize(forms.Where(form => form.Status == PayrollFilingStatus.Filed && (filter is null || form.Year == year)
                && form.People.Any(person => person.StaffMemberId == staffId))
            .OrderByDescending(form => form.Year)
            .Select(form => new { form.Year, form.Form }), JsonOptions);
    }
}
