using System.Net;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// The agreement editor on a real tenant, posted back as a browser posts it, every card together: saving an agreement
/// unchanged changes nothing, an agreement still on its earlier hours saves, a page shown again after a refused save
/// keeps each row's own values, the status moves only through the Lifecycle card, and Copy as a Draft leaves its
/// source's history behind.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class AgreementEditorTests
{
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = false };

    private readonly AgreementsTestHost _host;

    public AgreementEditorTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task SavingAnUnchangedAgreement_ChangesNoEntitlementRuleLineOrMilestone_NorItsStatus()
    {
        // Arrange: an active agreement with an entitlement, a coverage rule, a recurring line and a milestone.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement =>
        {
            agreement.Status = AgreementStatus.Active;
            agreement.Entitlements = [new AgreementEntitlement { Id = "ent-1", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            agreement.CoverageRules = [new CoverageRule { Include = true, WorkRoleIds = ["engineer"] }];
            agreement.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m, UnitCost = 20m }];
            agreement.Milestones = [new AgreementMilestone { Id = "m1", Name = "Kick-off", Amount = 500m, DueDate = new DateOnly(2027, 1, 15) }];
        });
        var before = await ReadAsync(tenant, id);
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act: the page posted back as drawn, with a status a crafted post adds.
        var (status, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        Assert.Equal(HttpStatusCode.OK, status);
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");
        fields.Add(new("Agreement.Status", nameof(AgreementStatus.Canceled)));
        Assert.Contains("75.00 USD", html, StringComparison.Ordinal);
        var saved = await PostAsync(client, action, fields);

        // Assert
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The save was refused ({saved.Status}): {Errors(saved.Html)}");
        var after = await ReadAsync(tenant, id);
        Assert.Equal(Json(before.Entitlements), Json(after.Entitlements));
        Assert.Equal(Json(before.CoverageRules), Json(after.CoverageRules));
        Assert.Equal(Json(before.Additions), Json(after.Additions));
        Assert.Equal(Json(before.Milestones), Json(after.Milestones));
        Assert.Equal(AgreementStatus.Active, after.Status);

        // A second unchanged save changes nothing either (a doubled entitlement id used to break it).
        (status, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        (action, fields) = TestForm.Read(html, "/agreements/edit/");
        saved = await PostAsync(client, action, fields);
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The second save was refused ({saved.Status}): {Errors(saved.Html)}");
        Assert.Equal(Json(before.Entitlements), Json((await ReadAsync(tenant, id)).Entitlements));

        // Neither save left an amendment.
        Assert.Empty(await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(id, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Europe/Paris", false)]
    public async Task AnAgreementWithoutATimeZone_IsShownAndSavedWithoutOne(string timeZoneId, bool offersNone)
    {
        // Arrange: without one, as an import leaves it.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement => (agreement.Status, agreement.TimeZoneId) = (AgreementStatus.Active, timeZoneId));
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act: the page posted back as a browser does, which posts the first choice of a list that has none selected.
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");
        var saved = await PostAsync(client, action, fields);

        // Assert
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The save was refused ({saved.Status}): {Errors(saved.Html)}");
        Assert.Equal(offersNone, html.Contains("Not set (its days are counted in UTC)", StringComparison.Ordinal));
        Assert.Equal(timeZoneId, (await ReadAsync(tenant, id)).TimeZoneId);
        Assert.Empty(await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(id, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task AnAgreementOnItsEarlierHours_SavesUnchanged()
    {
        // Arrange: an agreement of a kind made before entitlements, still counting 10 hours a month.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement =>
        {
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Hours = new AgreementHours { Kind = AgreementHoursKind.MonthlyAllowance, Hours = 10, RoundingMinutes = 15 };
            agreement.Entitlements = [];
        });
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");
        var saved = await PostAsync(client, action, fields);

        // Assert
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The save was refused ({saved.Status}): {Errors(saved.Html)}");
        var after = await ReadAsync(tenant, id);
        Assert.Equal(AgreementKinds.RecurringService, after.Kind);
        Assert.Equal(AgreementHoursKind.MonthlyAllowance, after.Hours.Kind);
        Assert.Equal(10, after.Hours.Hours);
        Assert.Equal(15, after.Hours.RoundingMinutes);
    }

    [Fact]
    public async Task AfterARefusedSave_EachRowKeepsItsOwnValues()
    {
        // Arrange: three recurring lines and three milestones, so that once the first is removed, the posted keys (1 and
        // 2) and the positions the page draws the rows at (0 and 1) share a key that names different rows.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement =>
        {
            agreement.Additions =
            [
                new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
                new AgreementAddition { Id = "srv", Description = "Servers", Quantity = 2, UnitPrice = 225m },
                new AgreementAddition { Id = "net", Description = "Network devices", Quantity = 4, UnitPrice = 40m },
            ];
            agreement.Milestones =
            [
                new AgreementMilestone { Id = "m1", Name = "Kick-off", Amount = 500m },
                new AgreementMilestone { Id = "m2", Name = "Go-live", Amount = 1500m },
                new AgreementMilestone { Id = "m3", Name = "Handover", Amount = 250m },
            ];
        });
        using var client = await _host.CreateAdminClientAsync(tenant);
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");

        // Act: the first line and the first milestone are removed (the repeater takes their fields out of the page),
        // and the name is emptied, so the save is refused and the page comes back.
        fields = WithoutRow(fields, "AgreementAdditions.Rows", 0);
        fields = WithoutRow(fields, "AgreementLifecycle.Milestones", 0);
        fields = [.. fields.Select(field => field.Key == "Agreement.Name" ? new KeyValuePair<string, string>(field.Key, string.Empty) : field)];
        var refused = await PostAsync(client, action, fields);

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        var (againAction, again) = TestForm.Read(refused.Html, "/agreements/edit/");

        // The page shows each kept row with its own values.
        Assert.Equal(["srv", "net"], ValuesOf(again, "AgreementAdditions.Rows", "Id"));
        Assert.Equal(["Servers", "Network devices"], ValuesOf(again, "AgreementAdditions.Rows", "Description"));
        Assert.Equal(["m2", "m3"], ValuesOf(again, "AgreementLifecycle.Milestones", "Id"));
        Assert.Equal(["Go-live", "Handover"], ValuesOf(again, "AgreementLifecycle.Milestones", "Name"));

        // Saved with the name given back, the agreement keeps the other lines and milestones as they were.
        again = [.. again.Select(field => field.Key == "Agreement.Name" ? new KeyValuePair<string, string>(field.Key, "Managed services") : field)];
        var saved = await PostAsync(client, againAction, again);

        // Assert
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The save was refused ({saved.Status}): {Errors(saved.Html)}");
        var after = await ReadAsync(tenant, id);
        Assert.Equal(
            [("srv", "Servers", 2m, 225m), ("net", "Network devices", 4m, 40m)],
            after.Additions.Select(line => (line.Id, line.Description, line.Quantity, line.UnitPrice)));
        Assert.Equal(
            [("m2", "Go-live", 1500m), ("m3", "Handover", 250m)],
            after.Milestones.Select(milestone => (milestone.Id, milestone.Name, milestone.Amount)));
    }

    [Fact]
    public async Task CopyAsADraft_LeavesItsSourcesHistoryBehind()
    {
        // Arrange: an agreement that was renewed and billed: a purchase, a billed milestone, which only a site with a
        // billing feature has (without one, the copy would gain a milestone nothing bills, and is refused).
        var tenant = await CreateTenantAsync();
        await BillAsync(_host, tenant);
        var id = await StoreAsync(tenant, agreement =>
        {
            agreement.Status = AgreementStatus.Renewed;
            agreement.VersionNumber = 2;
            agreement.CanceledUtc = new DateTime(2026, 5, 2, 0, 0, 0, DateTimeKind.Utc);
            agreement.Suspensions = [new AgreementSuspension { FromUtc = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc) }];
            agreement.ClosedPeriods = [new AgreementClosedPeriod { Id = "closed" }];
            agreement.ParentAgreementId = "earlier";
            agreement.RenewedById = "later";
            agreement.SignedUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
            agreement.Entitlements =
            [
                new AgreementEntitlement
                {
                    Id = "ent-1",
                    Kind = EntitlementKind.Hours,
                    Amount = 600,
                    Period = EntitlementPeriod.Month,
                    Purchases = [new EntitlementPurchase { Id = "p1", Amount = 120, From = new DateOnly(2026, 2, 1), To = new DateOnly(2026, 2, 28) }],
                },
            ];
            agreement.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m }];
            agreement.Milestones = [new AgreementMilestone { Id = "m1", Name = "Kick-off", Amount = 500m, Status = MilestoneStatus.Billed, BillableItemId = "item-1" }];
        });
        using var client = await _host.CreateAdminClientAsync(tenant);
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var token = TestForm.Read(html, "/agreements/edit/").Fields.First(field => field.Key == "__RequestVerificationToken");

        // Act
        var copied = await PostAsync(client, $"Admin/agreements/clone/{id}", [token]);

        // Assert
        Assert.True(copied.Status == HttpStatusCode.Redirect, $"The copy was refused ({copied.Status}).");
        Assert.Contains("/agreements/edit/", copied.Location, StringComparison.OrdinalIgnoreCase);
        var copy = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).Single(agreement => agreement.ItemId != id));
        Assert.Equal(AgreementStatus.Draft, copy.Status);
        Assert.Empty(Assert.Single(copy.Entitlements).Purchases);
        Assert.Equal(600, copy.Entitlements[0].Amount);
        var milestone = Assert.Single(copy.Milestones);
        Assert.Equal((MilestoneStatus.Pending, (string)null, 500m), (milestone.Status, milestone.BillableItemId, milestone.Amount));
        Assert.Equal("Workstations", Assert.Single(copy.Additions).Description);
        Assert.Null(copy.RenewedById);
        Assert.Null(copy.ParentAgreementId);
        Assert.Equal(1, copy.VersionNumber);
        Assert.Null(copy.CanceledUtc);
        Assert.Empty(copy.Suspensions ?? []);
        Assert.Empty(copy.ClosedPeriods ?? []);
        Assert.Null(copy.SignedUtc);

        // The source keeps all of it.
        var source = await ReadAsync(tenant, id);
        Assert.Equal("later", source.RenewedById);
    }

    [Theory]
    [InlineData(null, false, "America/New_York")]
    [InlineData(null, true, "America/New_York")]
    [InlineData("Europe/Paris", false, "Europe/Paris")]
    public async Task ACopy_GetsTheSitesTimeZone_WhenItsSourceHasNone(string stored, bool inTheEditor, string expected)
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.TimeZoneId = "America/New_York";
            await siteService.UpdateSiteSettingsAsync(site);
        });
        var id = await StoreAsync(tenant, agreement => agreement.TimeZoneId = stored);
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act: by Copy as a draft, and from the form of a new agreement that starts as a copy.
        var (_, html) = await GetAsync(client, inTheEditor ? $"Admin/agreements/create?cloneId={id}" : $"Admin/agreements/edit/{id}");
        var copied = inTheEditor && TestForm.Read(html, "/agreements/create") is var (action, fields)
            ? await PostAsync(client, action, fields)
            : await PostAsync(client, $"Admin/agreements/clone/{id}", [new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(html))]);

        // Assert
        Assert.True(copied.Status == HttpStatusCode.Redirect, $"The copy was refused ({copied.Status}): {Errors(copied.Html)}");
        var agreements = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList());
        Assert.Equal(expected, Assert.Single(agreements, agreement => agreement.ItemId != id).TimeZoneId);
        Assert.Equal(stored, Assert.Single(agreements, agreement => agreement.ItemId == id).TimeZoneId);
    }

    [Fact]
    public async Task ASaveOverSomeoneElsesChange_IsRefused_AndTheirChangeStays()
    {
        // Arrange: another save of the agreement is committed after this one has read it.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement => agreement.Status = AgreementStatus.Active);

        // Act: this request has read the agreement when it is canceled.
        var refused = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
            await _host.InTenantAsync(tenant, other => other.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, AgreementAction.Cancel, TestContext.Current.CancellationToken));
            edited.Notes = "Changed";
            await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);
            var session = services.GetRequiredService<global::YesSql.ISession>();

            try
            {
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);

                return false;
            }
            catch (global::YesSql.ConcurrencyException)
            {
                await session.CancelAsync();

                return true;
            }
        });

        // Assert
        Assert.True(refused);
        var after = await ReadAsync(tenant, id);
        Assert.Equal((AgreementStatus.Canceled, (string)null), (after.Status, after.Notes));
    }

    [Fact]
    public async Task OfTwoPeopleWithTheFormOpen_TheSecondIsRefused_AndKeepsWhatTheyTyped()
    {
        // Arrange: both open the form before either saves.
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement => agreement.Status = AgreementStatus.Active);
        using var client = await _host.CreateAdminClientAsync(tenant);
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");
        List<KeyValuePair<string, string>> With(string name, string value)
            => [.. fields.Select(field => field.Key == name ? new KeyValuePair<string, string>(field.Key, value) : field)];

        // Act: the first changes the end, the second the notes; the second then saves the page that came back.
        var first = await PostAsync(client, action, With("Agreement.EndDate", "2027-06-30"));
        var second = await PostAsync(client, action, With("Agreement.Notes", "Gate code 1234"));
        var (againAction, again) = TestForm.Read(second.Html, "/agreements/edit/");
        var insisted = await PostAsync(client, againAction, again);
        var after = await ReadAsync(tenant, id);

        // Assert
        Assert.True(first.Status == HttpStatusCode.Redirect, $"The first save was refused ({first.Status}): {Errors(first.Html)}");
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (second.Status, insisted.Status));
        Assert.Contains("Someone else changed the agreement", Errors(second.Html), StringComparison.Ordinal);
        Assert.Equal("Gate code 1234", again.Single(field => field.Key == "Agreement.Notes").Value.Trim());
        Assert.Equal((new DateOnly(2027, 6, 30), (string)null), (after.EndDate.Value, after.Notes));
    }

    [Fact]
    public async Task ChangingAnAllowance_InTheEditor_LeavesAnAmendment()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var id = await StoreAsync(tenant, agreement =>
        {
            agreement.Status = AgreementStatus.Active;
            agreement.Entitlements = [new AgreementEntitlement { Id = "ent-1", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
        });
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act: 20 hours in place of 10.
        var (_, html) = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(html, "/agreements/edit/");
        var amount = Assert.Single(fields, field => field.Key.EndsWith("].Amount", StringComparison.Ordinal) && field.Value == "10");
        fields = [.. fields.Select(field => field.Key == amount.Key ? new KeyValuePair<string, string>(field.Key, "20") : field)];
        var saved = await PostAsync(client, action, fields);

        // Assert
        Assert.True(saved.Status == HttpStatusCode.Redirect, $"The save was refused ({saved.Status}): {Errors(saved.Html)}");
        Assert.Equal(1200, (await ReadAsync(tenant, id)).Entitlements[0].Amount);
        var amendments = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(id, TestContext.Current.CancellationToken));
        Assert.Equal(["Entitlements: Support hours: Amount: 10 hours → 20 hours"], Assert.Single(amendments).Changes);
    }

    [Fact]
    public async Task TheEditor_OffersWhatABillingFeatureBills_OnlyWhenOneIsOn()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act
        var (_, without) = await GetAsync(client, "Admin/agreements/create");
        await BillAsync(_host, tenant);
        var (_, with) = await GetAsync(client, "Admin/agreements/create");

        // Assert: money, fixed-price and retainer agreements, a top-up's price and the milestones.
        foreach (var offered in new[] { "value=\"Retainer\"", "value=\"FixedPrice\"", "value=\"Money\"", ".TopUpPrice", "AgreementLifecycle.Milestones" })
        {
            Assert.DoesNotContain(offered, without, StringComparison.Ordinal);
            Assert.Contains(offered, with, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ThePortalPage_Answers_WithOnlyAgreementsOn()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act
        var (status, html) = await GetAsync(client, "account/agreements");

        // Assert
        Assert.True(status == HttpStatusCode.OK, $"account/agreements answered {status}.");
        Assert.Contains("agreements", html, StringComparison.OrdinalIgnoreCase);
    }

    // Says a feature bills agreements, as Agreements Billing does with AddAgreementBilling. The options are the tenant's
    // own, read once when it starts.
    internal static Task BillAsync(AgreementsTestHost host, TestTenant tenant)
        => host.InTenantAsync(tenant, services =>
        {
            var billing = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AgreementBillingOptions>>().Value;
            billing.PricedTopUps = true;
            billing.MoneyEntitlements = true;
            billing.Milestones = true;

            return Task.CompletedTask;
        });

    private Task<TestTenant> CreateTenantAsync()
        => _host.CreateTenantAsync(AgreementsConstants.Features.Agreements);

    private static async Task<(HttpStatusCode Status, string Html)> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<(HttpStatusCode Status, string Html, string Location)> PostAsync(HttpClient client, string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Headers.Location?.ToString());
    }

    private Task<string> StoreAsync(TestTenant tenant, Action<Agreement> configure)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Managed services";
            agreement.TimeZoneId = "UTC";
            agreement.Currency = "USD";
            agreement.StartDate = new DateOnly(2026, 1, 1);
            configure(agreement);
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private Task<Agreement> ReadAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken));

    // Takes a row out of a list as the repeater's Remove button does: its key and every field under it.
    private static List<KeyValuePair<string, string>> WithoutRow(List<KeyValuePair<string, string>> fields, string listName, int position)
    {
        var keys = fields.Where(field => field.Key == listName + ".Index").Select(field => field.Value).ToList();
        Assert.True(keys.Count > position, $"The page has no row {position} in {listName}.");
        var key = keys[position];

        return [.. fields.Where(field => !(field.Key == listName + ".Index" && field.Value == key) && !field.Key.StartsWith($"{listName}[{key}].", StringComparison.Ordinal))];
    }

    // The values of a field of each row of a list, in the order the rows are drawn.
    private static List<string> ValuesOf(List<KeyValuePair<string, string>> fields, string listName, string field)
        => [.. fields.Where(item => item.Key == listName + ".Index")
            .Select(index => fields.FirstOrDefault(item => item.Key == $"{listName}[{index.Value}].{field}").Value)];

    private static string Json(object value)
        => JsonSerializer.Serialize(value, _json);

    private static string Errors(string html)
    {
        var start = html?.IndexOf("validation-summary-errors", StringComparison.Ordinal) ?? -1;

        return start < 0 ? "(no validation summary)" : html.Substring(start, Math.Min(600, html.Length - start));
    }
}
