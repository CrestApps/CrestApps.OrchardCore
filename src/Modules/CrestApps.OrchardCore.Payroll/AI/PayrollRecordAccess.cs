using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

internal static class PayrollRecordAccess
{
    internal static async Task<string> CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var context = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var caller = services.GetService<IUserAccessor>()?.User;
        if (context?.User.Identity?.IsAuthenticated != true ||
            caller is not null && (caller.Identity?.IsAuthenticated != true ||
                caller.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } id ||
                id != context.User.FindFirstValue(ClaimTypes.NameIdentifier)))
        {
            return "Sign in to the payroll site as the same user before accessing pay.";
        }

        return await PasswordConfirmationRequests.DescribeUnconfirmedAsync(context, "Pay", cancellationToken);
    }
}
