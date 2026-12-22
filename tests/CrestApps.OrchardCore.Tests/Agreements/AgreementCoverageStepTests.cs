using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets.Agreements;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The step that writes coverage rules from Tickets' ticket terms (WP06-T05, recipe R7) against the golden migration
/// fixture: the rules it writes, its report (written, skipped, the new-ticket lookups before and after with the one change
/// the most-specific rule makes) and a second run that writes nothing; and the ticket resolver as an adapter of the
/// coverage service.
/// </summary>
public sealed class AgreementCoverageStepTests
{
    private static readonly DateOnly _workDate = new(2026, 12, 3);

    [Fact]
    public async Task TheStep_WritesTheFixturesRules_ReportsTheChangesAsExpected_AndASecondRunWritesNothing()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var expected = AgreementFixtures.MigrationReport;
        var probes = AgreementFixtures.MigrationInput["coverageProbes"].AsArray()
            .Select(probe => new TicketCoverageProbe(probe["id"].GetValue<string>(), probe["account"].GetValue<string>(), probe["desk"].GetValue<string>(), probe["ticketType"].GetValue<string>()))
            .ToList();

        // Act
        var first = await harness.RunAsync(services => services.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, probes, TestContext.Current.CancellationToken));
        var second = await harness.RunAsync(services => services.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, probes, TestContext.Current.CancellationToken));
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().GetAllAsync(TestContext.Current.CancellationToken), commit: false);

        // Assert
        var report = expected["coverage"];
        Assert.Equal(report["step"].GetValue<string>(), first.Step);
        Assert.Equal(report["agreementsRead"].GetValue<int>(), first.AgreementsRead);
        Assert.Equal(report["writtenIds"].AsArray().Select(id => id.GetValue<string>()), first.WrittenIds);
        Assert.Equal(report["skippedNoTermsIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedNoTermsIds);
        Assert.Equal(report["skippedAlreadyMigratedIds"].AsArray().Select(id => id.GetValue<string>()), first.SkippedAlreadyMigratedIds);
        Assert.Equal(report["probeCount"].GetValue<int>(), first.Probes.Count);
        Assert.Equal(report["coverageChanges"].GetValue<int>(), first.CoverageChanges);
        Assert.Equal(
            report["probes"].AsArray().Select(probe => $"{probe["probe"]} {probe["before"]} {probe["after"]} {probe["afterReason"]} {probe["changed"]}"),
            first.Probes.Select(probe => $"{probe.Probe} {probe.Before} {probe.After} {probe.AfterReason} {probe.Changed.ToString().ToLowerInvariant()}"));
        Assert.True(first.Verified);

        var rerun = expected["coverageRerun"];
        Assert.Equal(rerun["written"].GetValue<int>(), second.WrittenIds.Count);
        Assert.Equal(rerun["skippedNoTerms"].GetValue<int>(), second.SkippedNoTermsIds.Count);
        Assert.Equal(rerun["skippedAlreadyMigrated"].GetValue<int>(), second.SkippedAlreadyMigratedIds.Count);
        Assert.Equal(rerun["coverageChanges"].GetValue<int>(), second.CoverageChanges);

        foreach (var record in AgreementFixtures.MigrationRecords["agreements"].AsArray())
        {
            var agreement = stored.Single(item => item.ItemId == record["agreement"].GetValue<string>());

            Assert.Equal(
                record["coverageRules"].AsArray().Select(rule => string.Join(';', rule["Include"].GetValue<bool>(), string.Join('|', rule["SubjectFilters"].AsArray().Select(filter => filter["Kind"].GetValue<string>() + "=" + string.Join(',', filter["Values"].AsArray().Select(value => value.GetValue<string>())))))),
                agreement.CoverageRules.Select(rule => string.Join(';', rule.Include, string.Join('|', rule.SubjectFilters.Select(filter => filter.Kind + "=" + string.Join(',', filter.Values))))));
            Assert.Equal(record["ticketAgreementTermsKept"].GetValue<bool>(), agreement.TryGet<TicketAgreementTerms>(out _));
        }
    }

    [Fact]
    public async Task TheStep_TellsTheAdministratorsAboutTheSameChangesOnce()
    {
        // Arrange: the fixture, whose one new-ticket lookup chooses another agreement after the step.
        var (notifier, sent) = AgreementShapeReportNotifierTests.Create();
        await using var harness = await CreateHarnessAsync(notifier);
        var probes = AgreementFixtures.MigrationInput["coverageProbes"].AsArray()
            .Select(probe => new TicketCoverageProbe(probe["id"].GetValue<string>(), probe["account"].GetValue<string>(), probe["desk"].GetValue<string>(), probe["ticketType"].GetValue<string>()))
            .ToList();

        // Act: the step runs three times, as it would if it were asked again.
        var reports = new List<AgreementCoverageReport>();

        for (var run = 0; run < 3; run++)
        {
            reports.Add(await harness.RunAsync(services => services.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, probes, TestContext.Current.CancellationToken)));
        }

        // Assert: every run reports the change; only the first, which wrote the rules, tells the administrators.
        Assert.All(reports, report => Assert.True(report.CoverageChanges > 0));
        Assert.Single(sent);
    }

    [Fact]
    public async Task TheStep_SavesTheRules_BeforeItSaysTheyAreVerified()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();

        // Act: whoever runs the step saves nothing after it.
        var report = await harness.RunAsync(services => services.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, [], TestContext.Current.CancellationToken), commit: false);
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().GetAllAsync(TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.True(report.Verified);
        Assert.NotEmpty(report.WrittenIds);
        Assert.All(report.WrittenIds, id => Assert.NotEmpty(stored.Single(agreement => agreement.ItemId == id).CoverageRules));
    }

    [Fact]
    public async Task TheStep_IsNotVerified_WhenSomeoneChangedAnAgreementMeanwhile_AndRunsAgain()
    {
        // Arrange: the step's scope read the agreements before someone else saved one of them.
        await using var harness = await CreateHarnessAsync();
        await using var scope = harness.CreateScope();
        var read = await scope.ServiceProvider.GetRequiredService<ICatalog<Agreement>>().GetAllAsync(TestContext.Current.CancellationToken);
        var changed = read.First(agreement => agreement.TryGet<TicketAgreementTerms>(out _) && agreement.CoverageRules is not { Count: > 0 });
        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();
            var agreement = await store.FindByIdAsync(changed.ItemId, TestContext.Current.CancellationToken);
            agreement.Notes = "Changed meanwhile";
            await store.UpdateAsync(agreement, TestContext.Current.CancellationToken);
        });

        // Act
        var refused = await scope.ServiceProvider.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, [], TestContext.Current.CancellationToken);
        var again = await harness.RunAsync(services => services.GetRequiredService<TicketAgreementCoverageStep>().RunAsync(_workDate, [], TestContext.Current.CancellationToken));
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().FindByIdAsync(changed.ItemId, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.False(refused.Verified);
        Assert.True(again.Verified);
        Assert.Contains(changed.ItemId, again.WrittenIds);
        Assert.Equal("Changed meanwhile", stored.Notes);
        Assert.NotEmpty(stored.CoverageRules);
    }

    private static async Task<CalendarTestHarness> CreateHarnessAsync(IAgreementShapeReportObserver observer = null)
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAgreementsCore();
                services.AddScoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>();
                services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
                services.AddSingleton(Mock.Of<IClock>(value => value.UtcNow == AgreementFixtures.MigrationNow));
                services.AddSingleton<IAgreementShapeState, AgreementEntitlementsStepTests.InMemoryShapeState>();
                services.AddScoped<IAgreementCoverageFallback, TicketCoverageFallback>();
                services.AddScoped<TicketAgreementCoverageStep>();

                if (observer is not null)
                {
                    services.AddSingleton(observer);
                }
                services.AddScoped<ICoverageSubjectFilter>(_ => Mock.Of<ICoverageSubjectFilter>(filter => filter.Kind == TicketCoverageFilters.TicketType && filter.IgnoreCase));
            },
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider(), new AgreementTypeIndexProvider(), new AgreementCoverageIndexProvider()],
            [AgreementsConstants.CollectionName]);

        await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<ICatalog<Agreement>>();

            foreach (var agreement in AgreementFixtures.MigrationAgreements())
            {
                await store.CreateAsync(agreement, TestContext.Current.CancellationToken);
            }
        });

        return harness;
    }
}
