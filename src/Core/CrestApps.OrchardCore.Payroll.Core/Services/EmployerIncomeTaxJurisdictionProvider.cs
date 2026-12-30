using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The places the employers are registered with, for the tax pages.
/// </summary>
internal sealed class EmployerIncomeTaxJurisdictionProvider : IIncomeTaxJurisdictionProvider
{
    private readonly IEmployerManager _employers;

    public EmployerIncomeTaxJurisdictionProvider(IEmployerManager employers)
    {
        _employers = employers;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> ListAsync(CancellationToken cancellationToken = default)
        => (await _employers.GetAllAsync(cancellationToken))
            .SelectMany(employer => employer.Registrations ?? [])
            .Select(registration => registration.Jurisdiction)
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
