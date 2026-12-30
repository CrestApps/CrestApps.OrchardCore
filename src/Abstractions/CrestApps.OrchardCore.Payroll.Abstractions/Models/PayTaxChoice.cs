namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// What an employer does about taxes that are missing from pay that went out.
/// </summary>
public enum PayTaxChoice
{
    /// <summary>
    /// The person's share is taken from their pay in an open pay run.
    /// </summary>
    TakeFromPay,

    /// <summary>
    /// The taxes are recorded in an open pay run, and the employer pays the person's share.
    /// </summary>
    EmployerPays,

    /// <summary>
    /// The taxes are recorded in a run of their own that pays nothing else, and the employer pays the person's share.
    /// </summary>
    CorrectionRun,

    /// <summary>
    /// Nothing is recorded.
    /// </summary>
    Leave,
}
