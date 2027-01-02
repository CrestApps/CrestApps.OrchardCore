namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// What a person did to one of payroll's tax records.
/// </summary>
public enum PayrollActivityKind
{
    /// <summary>An amount was typed on a filing, in place of none.</summary>
    FilingAmountAdded,

    /// <summary>An amount typed on a filing was replaced by another.</summary>
    FilingAmountReplaced,

    /// <summary>An amount typed on a filing was taken back.</summary>
    FilingAmountRemoved,

    /// <summary>A record of employment was added.</summary>
    RecordOfEmploymentAdded,

    /// <summary>A record of employment was marked as issued.</summary>
    RecordOfEmploymentIssued,

    /// <summary>A draft record of employment was removed.</summary>
    RecordOfEmploymentRemoved,

    /// <summary>A recipe or a deployment plan added or changed a record of employment.</summary>
    RecordOfEmploymentImported,

    /// <summary>A recipe or a deployment plan added or changed an employer that has tax exceptions.</summary>
    TaxExceptionsImported,

    /// <summary>A hire was marked as reported to the state.</summary>
    NewHireReported,

    /// <summary>The mark that a hire was reported was taken back.</summary>
    NewHireReportRemoved,

    /// <summary>An agency's file schema was given to the site, or replaced.</summary>
    FileSchemaKept,

    /// <summary>An agency's file schema was removed.</summary>
    FileSchemaRemoved,
}
