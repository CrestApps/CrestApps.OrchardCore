namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>What kind of records the KPIs leave out.</summary>
public enum KpiDataIssueKind
{
    /// <summary>A data set couldn't be read, so none of its records are counted.</summary>
    Unreadable,

    /// <summary>A data set had more rows than are read, so only the first are counted.</summary>
    Truncated,

    /// <summary>Amounts in another currency had no exchange rate to the reporting currency, so they are left out.</summary>
    NoExchangeRate,

    /// <summary>The person may not see the figures of agreements, so no agreement's profitability is shown.</summary>
    NotPermitted,

    /// <summary>Agreements with revenue or a cost in a currency with no exchange rate to the agreement's have no
    /// profitability.</summary>
    NoProfitability,
}
