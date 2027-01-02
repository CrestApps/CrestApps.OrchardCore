using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>An employer of a state's W-2 file.</summary>
/// <param name="Employer">The employer; the people of its records are those of <paramref name="People"/>.</param>
/// <param name="AccountId">The employer's account number with the state, as typed.</param>
/// <param name="PrivatePlans">The numbers of the employer's approved private plans of the year, by program.</param>
/// <param name="People">The people.</param>
public sealed record StateW2Employer(Efw2Employer Employer, string AccountId, IReadOnlyDictionary<string, string> PrivatePlans, IReadOnlyList<StateW2Person> People);
