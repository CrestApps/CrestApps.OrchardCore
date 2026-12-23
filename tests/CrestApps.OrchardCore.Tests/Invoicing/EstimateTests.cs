using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// An estimate is numbered when it is sent and locked after, accepted or declined by the customer while it is valid,
/// revised under its number, expired by the sweep, and turned into a draft invoice: the whole of it, or its deposit as a
/// prepayment invoice, once each.
/// </summary>
public sealed class EstimateTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task Sending_NumbersTheEstimate_SetsItsExpiry_AndLocksIt()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await CreateAsync(harness);

        // Act
        var sent = await RunAsync(harness, commands => commands.SendAsync(draft.ItemId, TestContext.Current.CancellationToken));
        var again = await RunAsync(harness, commands => commands.SendAsync(draft.ItemId, TestContext.Current.CancellationToken));
        var change = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var stored = await manager.FindByIdAsync(draft.ItemId, TestContext.Current.CancellationToken);
            stored.Notes = "Changed";

            return await manager.ValidateAsync(stored, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Equal(("EST-1001", EstimateStatus.Sent, _today.AddDays(30), 100m), (sent.Estimate.Number, sent.Estimate.Status, sent.Estimate.ExpiryDate, sent.Estimate.Totals.Total));
        Assert.True(again.AlreadyDone);
        Assert.False(change.Succeeded);
        Assert.Contains("EstimateSent:EST-1001", harness.Observed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACommandThatFindsALockTaken_SaysThatItIsBusy_AndDoesNothing(bool isEstimateLocked)
    {
        // Arrange: another invoice is being made, or somebody changes the estimate.
        var isTaken = false;
        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((string key, TimeSpan _, TimeSpan? _) => (Mock.Of<ILocker>(), !isTaken || isEstimateLocked != key.StartsWith("Invoicing:Estimate:", StringComparison.Ordinal)));
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton(locks.Object));
        var draft = await CreateAsync(harness);

        // Act
        isTaken = true;
        var refused = await RunAsync(harness, commands => commands.SendAsync(draft.ItemId, TestContext.Current.CancellationToken));
        isTaken = false;
        var sent = await RunAsync(harness, commands => commands.SendAsync(draft.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((false, true), (refused.Succeeded, refused.IsBusy));
        Assert.Equal((true, false, false), (sent.Succeeded, sent.AlreadyDone, sent.IsBusy));
    }

    [Fact]
    public async Task Accepting_RecordsWhoAccepted_AndInvoicesTheWholeEstimate_WhenAskedTo()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft => draft.OnAcceptance = EstimateConversion.Full));

        // Act
        var nameless = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Today = _today }, TestContext.Current.CancellationToken));
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", IpAddress = "203.0.113.9", StatementShown = "By accepting, you agree to the terms.", Today = _today }, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(nameless.Succeeded);
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        var evidence = accepted.Estimate.AcceptanceEvidence;
        Assert.Equal((EstimateStatus.Invoiced, "Pat Doe", AssentMethod.Typed), (accepted.Estimate.Status, evidence.SignerName, evidence.Method));
        Assert.Null(accepted.Estimate.Acceptance);
        Assert.Equal(AssentHashing.Sha256(evidence.DocumentText), evidence.DocumentSha256);
        Assert.Equal("estimate/3", evidence.DocumentFormat);
        Assert.Contains("\"name\": \"Consulting\"", evidence.DocumentText, StringComparison.Ordinal);
        Assert.Equal("Estimate EST-1001", evidence.DocumentTitle);
        Assert.StartsWith("By accepting, you agree to the terms.", evidence.ConsentText, StringComparison.Ordinal);
        Assert.NotNull(evidence.Address);

        var invoice = await harness.FindInvoiceAsync(accepted.Invoice.ItemId);
        Assert.Equal((InvoiceStatus.Draft, InvoiceKind.Standard, InvoicingConstants.EstimateReferenceType, estimate.ItemId, "EST-1001", 100m), (invoice.Status, invoice.Kind, invoice.SourceType, invoice.SourceId, invoice.Reference, invoice.Totals.Total));
        Assert.Equal("Consulting", Assert.Single(invoice.Lines).Name);
        Assert.Equal(["EstimateSent:EST-1001", "EstimateAccepted:EST-1001", "EstimateConverted:EST-1001"], harness.Observed.Where(entry => entry.StartsWith("Estimate", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheTextOfAnEstimate_CoversWhatTheCustomerReads()
    {
        // Arrange
        var estimate = new Estimate { Number = "EST-1", Notes = "Two visits.", Terms = "Net 30", Footer = "Thank you", Reference = "R1", PurchaseOrderNumber = "PO1" };
        var text = EstimateAcceptanceText.Write(estimate, new BusinessDocument());

        // Act and assert: changing any of them changes the text.
        Assert.Equal(text, EstimateAcceptanceText.Write(estimate, new BusinessDocument()));

        foreach (var change in new Action<Estimate>[] { e => e.Notes = "One visit.", e => e.Terms = "Net 15", e => e.Footer = "Bye", e => e.Reference = "R2", e => e.PurchaseOrderNumber = "PO2" })
        {
            var changed = new Estimate { Number = "EST-1", Notes = "Two visits.", Terms = "Net 30", Footer = "Thank you", Reference = "R1", PurchaseOrderNumber = "PO1" };
            change(changed);
            Assert.NotEqual(text, EstimateAcceptanceText.Write(changed, new BusinessDocument()));
        }
    }

    [Fact]
    public void TheTextOfAnEstimate_IsFixedForItsVersion_AndReadsTheSameOnceStored()
    {
        // Arrange
        var estimate = new Estimate
        {
            Number = "EST-1",
            IssueDate = new DateOnly(2026, 12, 1),
            Currency = "USD",
            Issuer = null,
            BillTo = null,
            Lines = [new DocumentLine { Name = "Rock & roll", Quantity = 2m, UnitPrice = 50.00m, Net = 100.00m, Total = 100.00m }],
            Totals = new DocumentTotals { Subtotal = 100.00m, Total = 100.00m },
        };
        var stored = JsonSerializer.Deserialize<Estimate>(JsonSerializer.Serialize(estimate));
        stored.Totals.Total = 100m;

        // Act
        var document = new BusinessDocument
        {
            Title = "Estimate",
            Number = "EST-1",
            Recipient = new BusinessDocumentParty { Name = "Fabrikam", Lines = ["1 Main Street"] },
            Fields = [new BusinessDocumentField("Currency", "USD")],
            Columns = [new BusinessDocumentColumn("name", "Description"), new BusinessDocumentColumn("amount", "Amount")],
            Rows = [new BusinessDocumentRow { Cells = { ["amount"] = "$100.00", ["name"] = "Rock & roll" }, Detail = "Two shows" }],
            Totals = [new BusinessDocumentTotal("Total", "$100.00", emphasized: true)],
            Sections = [new BusinessDocumentSection("Job address", "2 Side Street")],
            Footer = "Valid with our conditions of sale.",
        };
        var text = EstimateAcceptanceText.Write(estimate, document);

        // Assert: "estimate/3" is written in evidence that is kept for years. A change here needs a new format version,
        // not another text in this test.
        Assert.Equal(text, EstimateAcceptanceText.Write(stored, document));
        Assert.Equal(
            """
            {
              "format": "estimate/3",
              "number": "EST-1",
              "revision": 1,
              "issueDate": "2026-12-01",
              "expiryDate": null,
              "currency": "USD",
              "pricesIncludeTax": false,
              "issuer": null,
              "billTo": null,
              "purchaseOrderNumber": null,
              "reference": null,
              "lines": [
                {
                  "kind": "Item",
                  "sku": null,
                  "name": "Rock & roll",
                  "description": null,
                  "quantity": "2",
                  "unit": null,
                  "unitPrice": "50",
                  "discountPercent": null,
                  "discountAmount": null,
                  "serviceStart": null,
                  "serviceEnd": null,
                  "net": "100",
                  "documentDiscount": "0",
                  "taxAmount": "0",
                  "total": "100",
                  "optional": false,
                  "included": true
                }
              ],
              "charges": [],
              "taxes": [],
              "totals": {
                "subtotal": "100",
                "discountTotal": "0",
                "chargeTotal": "0",
                "taxTotal": "0",
                "roundingAmount": "0",
                "total": "100"
              },
              "depositPercent": null,
              "depositAmount": null,
              "notes": null,
              "terms": null,
              "footer": null,
              "document": {
                "title": "Estimate",
                "number": "EST-1",
                "watermark": null,
                "issuer": null,
                "recipientTitle": null,
                "recipient": {
                  "name": "Fabrikam",
                  "lines": [
                    "1 Main Street"
                  ],
                  "taxId": null,
                  "email": null,
                  "phone": null,
                  "website": null
                },
                "shipToTitle": null,
                "shipTo": null,
                "fields": [
                  {
                    "label": "Currency",
                    "value": "USD"
                  }
                ],
                "columns": [
                  "Description",
                  "Amount"
                ],
                "rows": [
                  {
                    "kind": "Item",
                    "cells": [
                      "Rock & roll",
                      "$100.00"
                    ],
                    "detail": "Two shows"
                  }
                ],
                "totals": [
                  {
                    "label": "Total",
                    "value": "$100.00"
                  }
                ],
                "sections": [
                  {
                    "title": "Job address",
                    "text": "2 Side Street",
                    "imageSha256": null,
                    "imageDescription": null
                  }
                ],
                "footer": "Valid with our conditions of sale."
              }
            }
            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public async Task AnAcceptance_KeepsWhatTheTemplateAndOtherModulesAddedToTheEstimate()
    {
        // Arrange: the estimate has no footer of its own, so its template supplies one.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        harness.ApplyTemplate = document => document.Footer ??= "Deposits are never refunded.";
        harness.ContributeToDocument = document => document.Sections.Add(new BusinessDocumentSection("Job address", "2 Side Street"));
        var estimate = await SendAsync(harness, await CreateAsync(harness));

        // Act
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));

        // Assert
        var evidence = accepted.Estimate.AcceptanceEvidence;
        Assert.Contains("\"footer\": \"Deposits are never refunded.\"", evidence.DocumentText, StringComparison.Ordinal);
        Assert.Contains("\"text\": \"2 Side Street\"", evidence.DocumentText, StringComparison.Ordinal);
        Assert.True(AssentHashing.Matches(evidence.DocumentText, evidence.DocumentSha256));
    }

    [Fact]
    public async Task AnEstimateThatReadsDifferentlyThanItsPageDid_IsNotAccepted()
    {
        // Arrange: the customer reads the estimate, and then its template changes.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        harness.ApplyTemplate = document => document.Footer = "Deposits are refunded.";
        var estimate = await SendAsync(harness, await CreateAsync(harness));
        var shown = await HashAsync();
        harness.ApplyTemplate = document => document.Footer = "Deposits are never refunded.";

        // Act
        var refused = await AcceptAsync(shown);
        var afterRefusal = await FindAsync(harness, estimate.ItemId);
        var accepted = await AcceptAsync(await HashAsync());

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Equal((EstimateStatus.Sent, null), (afterRefusal.Status, afterRefusal.AcceptanceEvidence));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        Task<string> HashAsync()
            => harness.InScopeAsync(async services =>
            {
                var stored = await services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);

                return AssentHashing.Sha256(EstimateAcceptanceText.Write(stored, await services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(stored, TestContext.Current.CancellationToken)));
            });

        Task<EstimateCommandResult> AcceptAsync(string hash)
            => RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", DocumentShownSha256 = hash, Today = _today }, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("buyer1", "buyer1", null)]
    [InlineData("clerk1", null, "clerk1")]
    public async Task ASignedInUser_AcceptsAsThemself_OnlyWhenTheEstimateIsBilledToThem(string userId, string signerUserId, string otherUserId)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft => draft.BillTo.Party = new PartyRef(PartyKinds.User, "buyer1")));

        // Act
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", UserId = userId, Today = _today }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal((signerUserId, otherUserId), (accepted.Estimate.AcceptanceEvidence.SignerUserId, accepted.Estimate.AcceptanceEvidence.OtherSignedInUserId));
    }

    [Fact]
    public async Task AnAcceptanceKeptInTheFirstFormat_StillVerifies()
    {
        // Arrange: evidence as "estimate/1" wrote it, stored and read back.
        const string text = "{\n  \"format\": \"estimate/1\",\n  \"number\": \"EST-1001\",\n  \"footer\": null\n}";
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness));

        await harness.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEstimateStore>();
            var stored = await store.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);
            stored.Status = EstimateStatus.Accepted;
            stored.AcceptanceEvidence = new AssentEvidence { SignerName = "Pat Doe", DocumentFormat = "estimate/1", DocumentText = text, DocumentSha256 = AssentHashing.Sha256(text) };

            await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var again = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Someone", Today = _today }, TestContext.Current.CancellationToken));
        var evidence = (await FindAsync(harness, estimate.ItemId)).GetAcceptanceEvidence();

        // Assert
        Assert.True(again.AlreadyDone);
        Assert.Equal(("estimate/1", "Pat Doe"), (evidence.DocumentFormat, evidence.SignerName));
        Assert.True(AssentHashing.Matches(evidence.DocumentText, evidence.DocumentSha256));
    }

    [Fact]
    public async Task AnAcceptance_KeepsNoStatement_WhenTheCustomerWasShownNone()
    {
        // Arrange: an estimate without terms, whose page shows no statement.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft => draft.Terms = null));

        // Act
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Null(accepted.Estimate.AcceptanceEvidence.ConsentText);
        Assert.NotNull(accepted.Estimate.AcceptanceEvidence.DocumentText);
    }

    [Fact]
    public async Task AnAcceptanceStaffRecord_KeepsWhoRecordedIt_ButNotTheirAddressOrBrowser()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness));

        // Act
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "198.51.100.1",
            UserAgent = "Staff browser",
            RecordedByUserId = "staff1",
            StatementShown = "By accepting, you agree to the terms.",
            Today = _today,
        }, TestContext.Current.CancellationToken));

        // Assert
        var evidence = accepted.Estimate.AcceptanceEvidence;
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal((AssentMethod.Recorded, "staff1", "Pat Doe"), (evidence.Method, evidence.RecordedByUserId, evidence.SignerName));
        Assert.Null(evidence.Address);
        Assert.Null(evidence.UserAgent);
        Assert.Null(evidence.TypedName);
        Assert.Null(evidence.ConsentText);
    }

    [Fact]
    public async Task AnEstimateAcceptedBeforeTheEvidence_ReadsAsEvidence_AndIsNotAcceptedAgain()
    {
        // Arrange: an estimate an earlier version accepted, keeping only Acceptance.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness));

        await harness.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IEstimateStore>();
            var stored = await store.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);
            stored.Status = EstimateStatus.Accepted;
            stored.Acceptance = new EstimateAcceptance
            {
                Name = "Lee Legacy",
                AcceptedUtc = InvoicingTestHarness.Now,
                IpAddress = "203.0.113.5",
                TermsShown = "Net 30",
                UserId = "u7",
            };

            await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var again = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Someone", Today = _today }, TestContext.Current.CancellationToken));
        var legacy = await FindAsync(harness, estimate.ItemId);
        var evidence = legacy.GetAcceptanceEvidence();

        // Assert
        Assert.True(again.AlreadyDone);
        Assert.True(legacy.HasAcceptance());
        Assert.Null(legacy.AcceptanceEvidence);
        Assert.Equal(("Lee Legacy", "Lee Legacy", "u7", "Net 30", AssentMethod.Typed), (evidence.SignerName, evidence.TypedName, evidence.SignerUserId, evidence.ConsentText, evidence.Method));
        Assert.Equal((RemoteAddressStorageMode.PlainText, "203.0.113.5"), (evidence.Address.Mode, evidence.Address.Value));
        Assert.Null(new Estimate().GetAcceptanceEvidence());
    }

    [Fact]
    public async Task AnExpiredEstimate_CantBeAccepted_AndTheSweepExpiresIt()
    {
        // Arrange: valid until yesterday, and one valid next week.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var late = await SendAsync(harness, await CreateAsync(harness, draft => draft.ExpiryDate = _today.AddDays(-1)));
        var valid = await SendAsync(harness, await CreateAsync(harness, draft => draft.ExpiryDate = _today.AddDays(7)));

        // Act
        var accepted = await RunAsync(harness, commands => commands.AcceptAsync(late.ItemId, new EstimateAcceptanceRequest { Name = "Pat", Today = _today }, TestContext.Current.CancellationToken));
        var expired = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateCommandService>().ExpireDueAsync(_today, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(accepted.Succeeded);
        Assert.Equal(1, expired);
        Assert.Equal(EstimateStatus.Expired, (await FindAsync(harness, late.ItemId)).Status);
        Assert.Equal(EstimateStatus.Sent, (await FindAsync(harness, valid.ItemId)).Status);
        Assert.Contains($"EstimateExpired:{late.Number}", harness.Observed);
    }

    [Fact]
    public async Task ADeclinedEstimate_IsRevised_UnderItsNumber()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness));

        // Act
        var declined = await RunAsync(harness, commands => commands.DeclineAsync(estimate.ItemId, "Too expensive", TestContext.Current.CancellationToken));
        var revised = await RunAsync(harness, commands => commands.ReviseAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        var sent = await RunAsync(harness, commands => commands.SendAsync(revised.Estimate.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(declined.Succeeded, string.Join(" ", declined.Errors));
        Assert.True(revised.Succeeded, string.Join(" ", revised.Errors));
        Assert.Equal((2, estimate.ItemId, EstimateStatus.Draft), (revised.Estimate.Revision, revised.Estimate.RevisionOfId, revised.Estimate.Status));

        var original = await FindAsync(harness, estimate.ItemId);
        Assert.Equal((EstimateStatus.Canceled, revised.Estimate.ItemId, "Too expensive"), (original.Status, original.ReplacedById, original.DeclineReason));
        Assert.Equal("EST-1001-2", sent.Estimate.Number);
    }

    [Fact]
    public async Task TheDeposit_IsInvoicedOnce_ThenTheWork()
    {
        // Arrange: 30% of 100 asked as a deposit.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft => draft.DepositPercent = 30m));

        // Act
        var deposit = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Deposit, TestContext.Current.CancellationToken));
        var depositAgain = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Deposit, TestContext.Current.CancellationToken));
        var work = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var cancel = await RunAsync(harness, commands => commands.CancelAsync(estimate.ItemId, "No", TestContext.Current.CancellationToken));

        // Assert
        Assert.True(deposit.Succeeded, string.Join(" ", deposit.Errors));
        var prepayment = await harness.FindInvoiceAsync(deposit.Invoice.ItemId);
        Assert.Equal((InvoiceKind.Prepayment, 30m, DocumentLineKind.Deposit), (prepayment.Kind, prepayment.Totals.Total, Assert.Single(prepayment.Lines).Kind));
        Assert.True(depositAgain.AlreadyDone);
        Assert.Equal(deposit.Invoice.ItemId, depositAgain.Invoice.ItemId);

        Assert.True(work.Succeeded, string.Join(" ", work.Errors));
        Assert.Equal(InvoiceKind.Standard, (await harness.FindInvoiceAsync(work.Invoice.ItemId)).Kind);

        var stored = await FindAsync(harness, estimate.ItemId);
        Assert.Equal((EstimateStatus.Invoiced, 2), (stored.Status, stored.InvoiceIds.Count));
        Assert.False(cancel.Succeeded);
    }

    [Fact]
    public async Task TheDocument_IsAnEstimate_ValidUntilItsExpiry()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft => draft.DepositAmount = 25m));

        // Act
        var document = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((InvoicingConstants.BusinessDocumentKinds.Estimate, "Estimate", "EST-1001"), (document.Kind, document.Title, document.Number));
        Assert.Contains(document.Fields, field => field.Label == "Valid until");
        Assert.Contains(document.Sections, section => section.Title == "Deposit");
        Assert.Null(document.Watermark);
    }

    [Fact]
    public async Task TheDocument_ShowsWhatEachSectionComesTo_InTheEstimatesCurrency()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(harness, await CreateAsync(harness, draft =>
        {
            draft.Lines.Clear();
            draft.Lines.Add(new DocumentLine { Id = "s1", Kind = DocumentLineKind.Section, Name = "Labor" });
            draft.Lines.Add(new DocumentLine { Id = "l1", Name = "Network setup", Quantity = 10m, UnitPrice = 150m });
            draft.Lines.Add(new DocumentLine { Id = "s2", Kind = DocumentLineKind.Section, Name = "Hardware" });
            draft.Lines.Add(new DocumentLine { Id = "l2", Name = "Firewall", Quantity = 1m, UnitPrice = 1200m });
        }));

        // Act
        var (document, labor, hardware) = await harness.InScopeAsync(async services =>
        {
            var money = services.GetRequiredService<CrestApps.OrchardCore.Payments.IMoneyFormatter>();

            return (await services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, TestContext.Current.CancellationToken), money.Format(1500m, "USD"), money.Format(1200m, "USD"));
        });

        // Assert
        var subtotals = document.Rows.Where(row => row.Kind == BusinessDocumentRowKind.Subtotal).ToList();
        Assert.Equal(["Labor subtotal", "Hardware subtotal"], subtotals.Select(row => row.Cells["description"]));
        Assert.Equal([labor, hardware], subtotals.Select(row => row.Cells["amount"]));
        Assert.Equal(BusinessDocumentRowKind.Subtotal, document.Rows[2].Kind);
        Assert.Contains(document.Fields, field => field.Label == "Currency" && field.Value == "USD");
    }

    [Fact]
    public async Task TheDocument_LeavesOutAnEmptyCurrency()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await CreateAsync(harness);
        estimate.Currency = null;

        // Act
        var document = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, TestContext.Current.CancellationToken));

        // Assert
        Assert.DoesNotContain(document.Fields, field => field.Label == "Currency");
        Assert.DoesNotContain(document.Rows, row => row.Kind == BusinessDocumentRowKind.Subtotal);
    }

    [Fact]
    public async Task ASentEstimate_ImportsWithItsNumber_AndASecondImportKeepsIt()
    {
        // Arrange
        await using var source = await InvoicingTestHarness.CreateAsync();
        var estimate = await SendAsync(source, await CreateAsync(source));
        var json = CrestApps.OrchardCore.Invoicing.Deployments.InvoicingDocumentExport.Export(estimate);

        await using var target = await InvoicingTestHarness.CreateAsync();

        // Act
        var (first, second) = await target.InScopeAsync(async services =>
        {
            var importer = services.GetRequiredService<InvoicingDocumentImporter>();
            var store = services.GetRequiredService<IEstimateStore>();

            return (
                await importer.ImportEstimatesAsync([(System.Text.Json.Nodes.JsonObject)json.DeepClone()], store, TestContext.Current.CancellationToken),
                await importer.ImportEstimatesAsync([(System.Text.Json.Nodes.JsonObject)json.DeepClone()], store, TestContext.Current.CancellationToken));
        });

        // Assert
        Assert.Equal((1, 0), (first.Imported, first.Errors.Count));
        Assert.Equal(1, second.Kept + second.Imported);
        Assert.Equal(("EST-1001", EstimateStatus.Sent), ((await FindAsync(target, estimate.ItemId)).Number, (await FindAsync(target, estimate.ItemId)).Status));
    }

    private static Task<EstimateCommandResult> RunAsync(InvoicingTestHarness harness, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
        => harness.InScopeAsync(services => command(services.GetRequiredService<IEstimateCommandService>()));

    private static Task<Estimate> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    private static async Task<Estimate> SendAsync(InvoicingTestHarness harness, Estimate draft)
    {
        var sent = await RunAsync(harness, commands => commands.SendAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        return sent.Estimate;
    }

    private static Task<Estimate> CreateAsync(InvoicingTestHarness harness, Action<Estimate> configure = null)
        => harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            estimate.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 2m, UnitPrice = 50m });

            configure?.Invoke(estimate);

            var validation = await manager.ValidateAsync(estimate, TestContext.Current.CancellationToken);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate;
        });
}
