using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.PointOfSale.Models;
using CrestApps.OrchardCore.PointOfSale.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PointOfSale.AI;

/// <summary>
/// A tool that works a register's shift as the web register and the till app's API do: the caller needs Sell at
/// registers, and may use a register only when <see cref="PosShiftService.MaySellAtAsync"/> lets them (it is on, and they
/// are in one of its roles when it names any, or they manage registers). A register the caller may not sell at is "not
/// found", as on the API.
/// </summary>
internal abstract class RegisterShiftToolBase : PointOfSaleAIToolBase
{
    /// <inheritdoc/>
    protected override Permission Permission => PosPermissions.SellAtRegister;

    /// <summary>
    /// Returns a register the caller may sell at, or <see langword="null"/>.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="registerId">The register's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    protected static async Task<Register> FindRegisterAsync(IServiceProvider services, ClaimsPrincipal caller, string registerId, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(registerId) &&
            await services.GetRequiredService<IRegisterStore>().FindByIdAsync(registerId, cancellationToken) is { } register &&
            await services.GetRequiredService<PosShiftService>().MaySellAtAsync(caller, register)
                ? register
                : null;

    /// <summary>
    /// Returns the shift a tool works on: the one given by <c>shiftId</c>, or the open shift of the register given by
    /// <c>registerId</c>, at a register the caller may sell at.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was recorded".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The shift and its register, or the sentence that says why there is none.</returns>
    protected static async Task<(RegisterShift Shift, Register Register, string Error)> FindShiftAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, string refused, CancellationToken cancellationToken)
    {
        var shiftId = ReadString(arguments, "shiftId");
        var registerId = ReadString(arguments, "registerId");
        var shifts = services.GetRequiredService<IRegisterShiftStore>();

        if (shiftId is not null)
        {
            if (await shifts.FindByIdAsync(shiftId, cancellationToken) is not { } shift ||
                await FindRegisterAsync(services, caller, shift.RegisterId, cancellationToken) is not { } shiftRegister)
            {
                return (null, null, $"{refused}: there's no shift with the id '{shiftId}' at a register you may sell at. List the shifts with listRegisterShifts.");
            }

            return (shift, shiftRegister, null);
        }

        if (registerId is null)
        {
            return (null, null, $"{refused}: give the shift's id, or the register's id to use its open shift.");
        }

        if (await FindRegisterAsync(services, caller, registerId, cancellationToken) is not { } register)
        {
            return (null, null, $"{refused}: there's no register with the id '{registerId}' you may sell at. Find registers with listRecords and the kind posRegister.");
        }

        if (await shifts.FindOpenAsync(register.ItemId, cancellationToken) is not { } open)
        {
            return (null, register, $"{refused}: register '{register.Name}' has no open shift. Open one with openRegisterShift.");
        }

        return (open, register, null);
    }

    /// <summary>
    /// Describes a shift: its drawer and what it sold so far, the times in the site's time zone.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="shift">The shift.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    protected static async Task<object> DescribeAsync(IServiceProvider services, RegisterShift shift, CancellationToken cancellationToken)
    {
        var summary = shift.Summary ?? await services.GetRequiredService<PosShiftService>().SummarizeAsync(shift, cancellationToken);
        var expected = shift.ExpectedCash ?? shift.GetExpectedCash(summary.Cash);

        return new
        {
            id = shift.ItemId,
            registerId = shift.RegisterId,
            registerName = shift.RegisterName,
            status = shift.Status == RegisterShiftStatus.Open ? "open" : "closed",
            currency = shift.Currency,
            openedBy = shift.OpenedByName,
            openedAt = await LocalTimeAsync(services, shift.OpenedUtc),
            openingFloat = shift.OpeningFloat,
            movedCash = (shift.CashMovements ?? []).Sum(movement => movement.Amount),
            sales = summary.Sales,
            total = summary.Total,
            cash = summary.Cash,
            card = summary.Card,
            refunded = summary.Refunded,
            expectedCash = expected,
            countedCash = shift.CountedCash,
            difference = shift.CountedCash is { } counted ? counted - expected : (decimal?)null,
            closedBy = shift.ClosedByName,
            closedAt = await LocalTimeAsync(services, shift.ClosedUtc),
        };
    }

    /// <summary>
    /// Returns whether an amount has at most two decimals, as the till takes it.
    /// </summary>
    /// <param name="amount">The amount.</param>
    protected static bool IsWholeCents(decimal amount)
        => decimal.Round(amount, 2) == amount;

    /// <summary>
    /// Writes an amount for a sentence.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The currency.</param>
    protected static string Money(decimal amount, string currency)
        => $"{amount.ToString("0.00", CultureInfo.InvariantCulture)} {currency}";
}
