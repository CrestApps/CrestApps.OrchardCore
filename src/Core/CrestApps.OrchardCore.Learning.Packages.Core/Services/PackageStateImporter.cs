using System.Reflection;
using CrestApps.OrchardCore.Learning.Packages.Core.Scorm;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Learning.Packages.Services;
using CrestApps.OrchardCore.Learning.Services;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Packages.Core.Services;

/// <summary>
/// Writes past package states straight to the store.
/// </summary>
public sealed class PackageStateImporter : IPackageStateImporter
{
    private static readonly PropertyInfo[] _properties =
    [
        .. typeof(PackageRuntimeState).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0),
    ];

    private readonly PackageRuntimeStore _store;
    private readonly IEnrollmentStore _enrollments;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PackageStateImporter"/> class.
    /// </summary>
    /// <param name="store">The state store.</param>
    /// <param name="enrollments">The enrollment store.</param>
    /// <param name="clock">The clock.</param>
    public PackageStateImporter(PackageRuntimeStore store, IEnrollmentStore enrollments, IClock clock)
    {
        _store = store;
        _enrollments = enrollments;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<PackageStateImportResult> ImportAsync(PackageRuntimeState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (string.IsNullOrWhiteSpace(state.EnrollmentId) || string.IsNullOrWhiteSpace(state.PackageItemId))
        {
            return new PackageStateImportResult { Error = PackageStateImportError.Incomplete };
        }

        // The enrollment must be the named person's, in the named course, and the values must be the standard's: an
        // import is data like any other.
        var enrollment = await _enrollments.FindByIdAsync(state.EnrollmentId, cancellationToken);

        if (enrollment is null
            || !string.Equals(enrollment.UserId, state.UserId, StringComparison.Ordinal)
            || (!string.IsNullOrEmpty(state.CourseId) && !string.Equals(enrollment.CourseId, state.CourseId, StringComparison.Ordinal)))
        {
            return new PackageStateImportResult { Error = PackageStateImportError.WrongEnrollment };
        }

        if (PackageStateValues.Problem(state) is { } problem)
        {
            return new PackageStateImportResult { Error = PackageStateImportError.InvalidValue, InvalidValue = problem };
        }

        state.CourseId = enrollment.CourseId;

        if (PackagesConstants.Standards.IsScorm2004(state.Standard))
        {
            state.Cmi2004 ??= new Scorm2004Cmi();
        }
        else
        {
            state.Cmi ??= new Scorm12Cmi();
        }

        // An imported state never carries a launch: the next launch on this site starts a session.
        state.CurrentLaunchId = null;

        var existing = (string.IsNullOrEmpty(state.ItemId) ? null : await _store.FindByIdAsync(state.ItemId, cancellationToken))
            ?? await _store.FindAsync(state.EnrollmentId, state.PackageItemId, cancellationToken);

        if (!string.IsNullOrEmpty(state.ImportedFrom))
        {
            state.ImportedUtc = existing?.ImportedUtc ?? _clock.UtcNow;
        }

        state.ItemId = existing?.ItemId ?? (string.IsNullOrEmpty(state.ItemId) ? IdGenerator.GenerateId() : state.ItemId);

        if (existing is null)
        {
            await _store.CreateAsync(state, cancellationToken);

            return new PackageStateImportResult { State = state, Created = true };
        }

        // Copied onto the instance the session tracks; saving the given one would store a second document.
        Array.ForEach(_properties, property => property.SetValue(existing, property.GetValue(state)));
        await _store.UpdateAsync(existing, cancellationToken);

        return new PackageStateImportResult { State = existing };
    }
}
