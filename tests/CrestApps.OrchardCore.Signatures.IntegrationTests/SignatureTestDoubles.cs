using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Signatures.IntegrationTests;

/// <summary>
/// What goes wrong on purpose in a test, for the requests of one signer only.
/// </summary>
public sealed class SignatureFaults
{
    /// <summary>
    /// Gets or sets the signer whose requests an observer throws for.
    /// </summary>
    public string ObserverThrowsFor { get; set; }

    /// <summary>
    /// Gets or sets the signer whose requests an observer's write fails for, when it is saved.
    /// </summary>
    public string ObserverWriteFailsFor { get; set; }

    /// <summary>
    /// Gets or sets the signer whose certificates can't be kept.
    /// </summary>
    public string CertificateFailsFor { get; set; }

    /// <summary>
    /// Gets the requests the observer was told of when they were made, and whether each was saved by then.
    /// </summary>
    public IDictionary<string, bool> SavedWhenTold { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);
}

/// <summary>
/// An observer that fails when a test says so.
/// </summary>
public sealed class FaultyObserver : ISignatureObserver
{
    private readonly SignatureFaults _faults;
    private readonly SignatureRequestStore _requests;
    private readonly IStore _store;

    public FaultyObserver(
        SignatureFaults faults,
        SignatureRequestStore requests,
        IStore store)
    {
        _faults = faults;
        _requests = requests;
        _store = store;
    }

    public async Task RequestedAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken = default)
    {
        await using var session = _store.CreateSession();

        _faults.SavedWhenTold[request.ItemId] = await new SignatureRequestStore(session).FindByIdAsync(request.ItemId, cancellationToken) is not null;
    }

    public async Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Signer.Name == _faults.ObserverThrowsFor)
        {
            throw new InvalidOperationException("The observer failed on purpose.");
        }

        if (request.Signer.Name != _faults.ObserverWriteFailsFor)
        {
            return;
        }

        // Another request changed the record after this one read it, so the write below fails when it is saved.
        var mine = await _requests.FindFreshAsync(request.ItemId, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var theirs = new SignatureRequestStore(session);
            var other = await theirs.FindByIdAsync(request.ItemId, cancellationToken);
            other.Message = "Theirs";
            await theirs.UpdateAsync(other, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        mine.Message = "Mine";
        await _requests.UpdateAsync(mine, cancellationToken);
    }
}

/// <summary>
/// A kind of record whose files no one may read, not even an administrator.
/// </summary>
public sealed class LockedRecordAccess : IAttachmentAccessProvider
{
    /// <summary>
    /// The kind of record.
    /// </summary>
    public const string Kind = "LockedTestRecord";

    public string OwnerKind => Kind;

    public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}

/// <summary>
/// The certificate service, unable to keep a certificate when a test says so.
/// </summary>
public sealed class FaultyCertificates : ISignatureCertificateService
{
    private readonly DefaultSignatureCertificateService _certificates;
    private readonly SignatureFaults _faults;

    public FaultyCertificates(IServiceProvider services, SignatureFaults faults)
    {
        _certificates = ActivatorUtilities.CreateInstance<DefaultSignatureCertificateService>(services);
        _faults = faults;
    }

    public Task<SignatureCertificate> RenderAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => _certificates.RenderAsync(request, cancellationToken);

    public Task<string> StoreAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => request.Signer.Name == _faults.CertificateFailsFor
            ? throw new IOException("The file store failed on purpose.")
            : _certificates.StoreAsync(request, cancellationToken);

    public Task<SignatureCertificate> GetAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => _certificates.GetAsync(request, cancellationToken);

    public Task<SignatureIntegrity> VerifyAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => _certificates.VerifyAsync(request, cancellationToken);
}

/// <summary>
/// A clock some time ahead.
/// </summary>
public sealed class LaterClock : IClock
{
    private readonly IClock _clock;
    private readonly TimeSpan _ahead;

    public LaterClock(IClock clock, TimeSpan ahead)
    {
        _clock = clock;
        _ahead = ahead;
    }

    public DateTime UtcNow => _clock.UtcNow + _ahead;

    public ITimeZone[] GetTimeZones() => _clock.GetTimeZones();

    public ITimeZone GetTimeZone(string timeZoneId) => _clock.GetTimeZone(timeZoneId);

    public ITimeZone GetSystemTimeZone() => _clock.GetSystemTimeZone();

    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
}
