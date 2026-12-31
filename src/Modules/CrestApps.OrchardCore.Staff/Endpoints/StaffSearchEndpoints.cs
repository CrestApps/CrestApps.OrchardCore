using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Staff.ViewComponents;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Staff.Endpoints;

/// <summary>
/// The search behind the staff picker: working staff members as <c>{ value, text }</c> items, or everyone with
/// <c>includeInactive=true</c>, where those not working now are marked.
/// </summary>
internal static class StaffSearchEndpoints
{
    public const string RouteName = "CrestApps.Staff.Search";

    public static IEndpointRouteBuilder AddStaffSearchEndpoint(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("Admin/api/staff/search", HandleAsync)
            .RequireAuthorization()
            .WithName(RouteName);

        return builder;
    }

    internal static async Task<IResult> HandleAsync(
        string query,
        string capability,
        string valueType,
        string excludeId,
        bool? includeInactive,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IStaffDirectory directory,
        IClock clock,
        IStringLocalizer<StaffPickerViewComponent> S,
        CancellationToken cancellationToken)
    {
        // Choosing a person is part of editing records in many modules, so anyone who may search users may search staff.
        if (!await authorizationService.AuthorizeAsync(httpContext.User, StaffPermissions.ViewStaff)
            && !await authorizationService.AuthorizeAsync(httpContext.User, UserSearchPermissions.SearchUsers))
        {
            return Results.Forbid();
        }

        var byUser = string.Equals(valueType, "userId", StringComparison.OrdinalIgnoreCase);
        var people = await directory.SearchAsync(query, capability, requireUser: byUser, take: 30, includeInactive: includeInactive == true, cancellationToken);
        var today = DateOnly.FromDateTime(clock.UtcNow);

        var items = people
            .Where(person => string.IsNullOrEmpty(excludeId) || person.ItemId != excludeId)
            .Select(person => new StaffSearchItem
            {
                Value = byUser ? person.UserId : person.ItemId,
                Text = TextOf(person, today, S),
                IsEnabled = true,
            })
            .Where(item => !string.IsNullOrEmpty(item.Value))
            .ToArray();

        return Results.Ok<IEnumerable<StaffSearchItem>>(items);
    }

    private static string TextOf(StaffMember person, DateOnly today, IStringLocalizer S)
    {
        var text = string.IsNullOrEmpty(person.JobTitle) ? person.DisplayName : $"{person.DisplayName} ({person.JobTitle})";

        return person.IsEmployedOn(today) ? text : S["{0}, not working now", text].Value;
    }

    internal sealed class StaffSearchItem
    {
        public string Value { get; set; }

        public string Text { get; set; }

        public bool IsEnabled { get; set; }
    }
}
