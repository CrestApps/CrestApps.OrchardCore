namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// An entry of an approved period, as posting sees it.
/// </summary>
/// <param name="Id">The entry's id.</param>
/// <param name="StartUtc">When it starts; it sets the counting order.</param>
/// <param name="Minutes">Its logged minutes.</param>
/// <param name="StageBillable">Whether its stage is billed (the stage's Billable category).</param>
/// <param name="ChargedTo">The record it is charged to, as <c>Kind:Id</c>, or <see langword="null"/>.</param>
/// <param name="IsWorkOrder">Whether it is work order labor, which Work Orders bills.</param>
/// <param name="BillRate">Its bill rate: the rate of its snapshot, or the rate resolved now.</param>
/// <param name="Currency">The currency of its bill rate, whose minor unit its amount is rounded to.</param>
public sealed record TimePostingEntry(string Id, DateTime StartUtc, int Minutes, bool StageBillable, string ChargedTo, bool IsWorkOrder, decimal BillRate, string Currency = null);
