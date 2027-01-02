using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Writes the parts of a pay statement the payroll tools answer with. They never hold a tax number, a bank account or an
/// address.
/// </summary>
internal static class PayStatementAnswers
{
    /// <summary>
    /// Writes each earning, deduction and tax.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <returns>The lines.</returns>
    public static IEnumerable<object> Lines(PayStatement statement, IReadOnlyDictionary<string, PayCode> codes)
        => Lines(statement.Lines, codes);

    /// <summary>
    /// Writes the lines of a pay that was worked out.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="codes">The pay codes by their id.</param>
    /// <returns>The lines, for an answer.</returns>
    public static IEnumerable<object> Lines(IEnumerable<PayStatementLine> lines, IReadOnlyDictionary<string, PayCode> codes)
        => lines.Select(line => new
        {
            code = line.PayCodeId is not null && codes.TryGetValue(line.PayCodeId, out var code) ? code.Code : line.TaxCode,
            description = line.Description,
            type = line.Type.ToString(),
            paidByEmployer = line.Type == PayLineType.Tax && line.Payer == PayLinePayer.Employer,
            hours = line.Hours,
            rate = line.Rate,
            amount = line.Amount,
        });

    /// <summary>
    /// Writes how net pay is paid, never to which account.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The payments.</returns>
    public static IEnumerable<object> Payments(PayStatement statement)
        => statement.Payments.Select(payment => new { method = Method(payment.Method), amount = payment.Amount });

    /// <summary>
    /// Writes how net pay is paid, with the number by which a payment is paid again and whether it went out.
    /// </summary>
    /// <param name="statement">The pay statement.</param>
    /// <returns>The payments, for an answer.</returns>
    public static IEnumerable<object> NumberedPayments(PayStatement statement)
        => statement.Payments.Select((payment, index) => new
        {
            payment = index + 1,
            method = Method(payment.Method),
            amount = payment.Amount,
            sent = !string.IsNullOrEmpty(payment.ReferenceId),
            reference = payment.Reference,
            problem = payment.Problem,
        });

    /// <summary>
    /// Writes the time-off balances printed on the statement.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The balances.</returns>
    public static IEnumerable<object> Balances(PayStatement statement)
        => statement.Balances.Select(balance => new { name = balance.Name, unit = balance.Unit, balance = balance.Balance });

    /// <summary>
    /// Says how a payment of net pay is made.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The words.</returns>
    public static string Method(NetPayMethod method)
        => method == NetPayMethod.BankAccount ? "Deposit" : "Check";

    /// <summary>
    /// Adds up what a person's own taxes take.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The amount.</returns>
    public static decimal EmployeeTaxes(PayStatement statement)
        => statement.Lines.Where(line => line.Type == PayLineType.Tax && line.Payer == PayLinePayer.Employee).Sum(line => line.Amount);

    /// <summary>
    /// Adds up what a person's deductions take.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The amount.</returns>
    public static decimal Deductions(PayStatement statement)
        => statement.Lines.Where(line => line.Type == PayLineType.Deduction).Sum(line => line.Amount);
}
