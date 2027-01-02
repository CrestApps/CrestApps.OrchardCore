using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Tests.Plaid;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Admin;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// Filing Form 941 through TaxBandits: it is saved, sent and asked for, the keys and the PIN are never kept with it, and
/// a return that may have been sent is never sent twice.
/// </summary>
public sealed class TaxBanditsEFileTransportTests
{
    private const string Create = "v1.7.3/Form941/Create";
    private const string Update = "v1.7.3/Form941/Update";
    private const string Transmit = "v1.7.3/Form941/Transmit";
    private const string Status = "v1.7.3/Form941/Status";
    private const string SignIn = "v2/tbsauth";
    private const string Pin = "9876543210";

    private static readonly DateTime _now = new(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ClaimsPrincipal _filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

    [Fact]
    public async Task AToken_IsUsedOnlyWithTheKeysThatGotIt()
    {
        var handler = Handler();
        await using var harness = await CreateHarnessAsync(handler);

        await harness.RunAsync(async services =>
        {
            var client = services.GetRequiredService<TaxBanditsClient>();
            var keys = new TaxBanditsKeys(IsTest: true, "other-id", "secret-1", "user-1");

            await client.SignInAsync(keys);
            await client.SignInAsync(keys);
            await client.SignInAsync(keys with { ClientSecret = "secret-2" });
            await client.SignInAsync(keys with { UserToken = "user-2" });
        });

        Assert.Equal(3, handler.CallsTo(SignIn).Count());
    }

    [Fact]
    public async Task AReturn_IsSentAndAccepted_AndTheFilingIsFiledWithTheAgencysNumber()
    {
        // Arrange
        var handler = Handler()
            .Answer(Status, Answer("Transmitted"))
            .Answer(Status, Answer("Accepted", reference: """{ "FiledWith": "IRS", "RefNumber": "32133920250733204005", "ElectronicPostMark": "2027-01-19T06:36:39.027-05:00" }"""));
        await using var harness = await CreateHarnessAsync(handler);
        var filingId = await PrepareAsync(harness);

        // Act
        var submitted = await SubmitAsync(harness, filingId);
        var waiting = await CheckAsync(harness, submitted.Submission.ItemId);
        var accepted = await CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        // Assert
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Equal((EFileSubmissionStatus.Submitted, "sub-1/rec-1"), (submitted.Submission.Status, submitted.Submission.ExternalId));
        Assert.Equal(EFileSubmissionStatus.Submitted, waiting.Status);
        Assert.Equal((EFileSubmissionStatus.Accepted, "32133920250733204005"), (accepted.Status, accepted.ConfirmationNumber));
        Assert.Equal((PayrollFilingStatus.Filed, new DateOnly(2027, 1, 19), "32133920250733204005"), (filing.Status, filing.FiledOn, filing.Reference));

        // Every call goes to the live hosts; the PIN is in the call and not in the file kept.
        Assert.Equal(["api.taxbandits.com", "oauth.expressauth.net"], handler.Calls.Select(call => call.Request.RequestUri.Host).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(Pin, (string)handler.CallsTo(Create).Single().Body["Form941Records"][0]["ReturnHeader"]["SignatureDetails"]["OnlineSignaturePIN"]["PIN"]);
        Assert.DoesNotContain(Pin, Encoding.UTF8.GetString(Convert.FromBase64String(submitted.Submission.Content)), StringComparison.Ordinal);
        Assert.Equal("Bearer token-1", handler.CallsTo(Transmit).Single().Request.Headers.Authorization.ToString());
        Assert.Equal("rec-1", (string)handler.CallsTo(Transmit).Single().Body["RecordIds"][0]);
        Assert.Equal("?SubmissionId=sub-1&RecordIds=rec-1", handler.CallsTo(Status).First().Request.RequestUri.Query);
        Assert.Single(handler.CallsTo(SignIn));
    }

    [Fact]
    public async Task ARejectedReturn_SaysWhy_AndIsSentAgainInItsPlace()
    {
        var handler = Handler().Answer(Update, Answer("Created")).Answer(Status, Answer("Rejected", errors: """[{ "Id": "R0000-151", "Name": "Rejected Record", "Message": "The PIN is not valid" }]"""));
        await using var harness = await CreateHarnessAsync(handler);
        var filingId = await PrepareAsync(harness);

        var first = await SubmitAsync(harness, filingId);
        var rejected = await CheckAsync(harness, first.Submission.ItemId);
        var second = await SubmitAsync(harness, filingId);

        Assert.Equal(EFileSubmissionStatus.Rejected, rejected.Status);
        Assert.Contains("R0000-151: The PIN is not valid", rejected.Messages);
        Assert.Equal((EFileSubmissionStatus.Submitted, "sub-1/rec-1"), (second.Submission.Status, second.Submission.ExternalId));

        var update = handler.CallsTo(Update).Single();

        Assert.Equal((HttpMethod.Put, "sub-1", "rec-1"), (update.Request.Method, (string)update.Body["SubmissionId"], (string)update.Body["Form941Records"][0]["RecordId"]));
        Assert.Single(handler.CallsTo(Create));
        Assert.Equal(2, handler.CallsTo(Transmit).Count());
    }

    [Fact]
    public async Task AReturnTaxBanditsRefuses_Fails_AndReachesNoOne()
    {
        var handler = Handler(create: """{ "StatusCode": 400, "StatusName": "BadRequest", "Form941Records": { "SuccessRecords": null, "ErrorRecords": [{ "SequenceId": "1", "Errors": [{ "Id": "F00", "Name": "Business.Phone", "Message": "Enter a valid phone" }] }] }, "Errors": null }""", createStatus: HttpStatusCode.BadRequest);
        await using var harness = await CreateHarnessAsync(handler);

        var result = await SubmitAsync(harness, await PrepareAsync(harness));

        Assert.Equal(EFileSubmissionStatus.Failed, result.Submission.Status);
        Assert.Equal(["Business.Phone: Enter a valid phone"], result.Submission.Messages);
        Assert.Empty(handler.CallsTo(Transmit));
    }

    [Fact]
    public async Task ASendWithoutAnAnswer_CountsAsSent_UntilTaxBanditsSaysItNeverWas()
    {
        var handler = Handler(transmit: "<html>down</html>", transmitStatus: HttpStatusCode.BadGateway).Answer(Status, Answer("Created"));
        var now = _now;
        await using var harness = await CreateHarnessAsync(handler, now: () => now);
        var filingId = await PrepareAsync(harness);

        var sent = await SubmitAsync(harness, filingId);
        var again = await SubmitAsync(harness, filingId);
        var soon = await CheckAsync(harness, sent.Submission.ItemId);

        now = _now.AddHours(2);

        var later = await CheckAsync(harness, sent.Submission.ItemId);

        Assert.Equal(EFileSubmissionStatus.Submitted, sent.Submission.Status);
        Assert.Contains("did not confirm", Assert.Single(sent.Submission.Messages), StringComparison.Ordinal);
        Assert.False(again.Succeeded);
        Assert.Single(handler.CallsTo(Transmit));
        Assert.Equal(EFileSubmissionStatus.Submitted, soon.Status);
        Assert.Equal(EFileSubmissionStatus.Failed, later.Status);
    }

    [Fact]
    public async Task ATest_GoesToTheSandbox_AndFilesNothing()
    {
        var handler = Handler().Answer(Status, Answer("Accepted"));
        await using var harness = await CreateHarnessAsync(handler);
        var filingId = await PrepareAsync(harness);

        var submitted = await SubmitAsync(harness, filingId, isTest: true);
        var accepted = await CheckAsync(harness, submitted.Submission.ItemId);
        var filing = await harness.RunAsync(services => services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(filingId).AsTask(), commit: false);

        Assert.Equal(["testapi.taxbandits.com", "testoauth.expressauth.net"], handler.Calls.Select(call => call.Request.RequestUri.Host).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal((EFileSubmissionStatus.Accepted, true, "rec-1"), (accepted.Status, accepted.IsTest, accepted.ConfirmationNumber));
        Assert.Equal(PayrollFilingStatus.Draft, filing.Status);
    }

    [Fact]
    public async Task WithoutKeysOrPin_NothingIsSent_AndNoSubmissionIsKept()
    {
        var handler = Handler();
        await using var harness = await CreateHarnessAsync(handler, hasKeys: false);
        var filingId = await PrepareAsync(harness, hasPin: false);

        var result = await SubmitAsync(harness, filingId);

        Assert.Equal(2, result.Errors.Count);
        Assert.Null(result.Submission);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    public async Task RefusedKeys_FailTheSubmission()
    {
        var handler = new FakePlaidHandler().Answer(SignIn, """{ "StatusCode": 401, "StatusName": "Unauthorized", "StatusMessage": "Invalid credentials" }""", HttpStatusCode.Unauthorized);
        await using var harness = await CreateHarnessAsync(handler);

        var result = await SubmitAsync(harness, await PrepareAsync(harness));

        Assert.Equal(EFileSubmissionStatus.Failed, result.Submission.Status);
        Assert.Contains("Invalid credentials", Assert.Single(result.Submission.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheReturn_IsOfferedOnlyThroughTaxBandits_NotToFileByHand()
    {
        await using var harness = await CreateHarnessAsync(Handler());
        var filingId = await PrepareAsync(harness);

        var options = await harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            return eFiling.GetOptions(await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, filingId)).Select(option => (option.Format.Name, option.Transport.Name)).ToList();
        }, commit: false);

        Assert.Equal([(PayrollFilingJsonEFileFormat.FormatName, ManualEFileTransport.TransportName), (TaxBanditsConstants.FormatName, TaxBanditsConstants.TransportName)], options.Order());
    }

    [Fact]
    public void TheKeys_AreSignedIntoAToken_AsTheApiDocumentsIt()
    {
        var token = TaxBanditsClient.Sign(new TaxBanditsKeys(true, "client", "secret", "user"), 1694585458).Split('.');

        Assert.Equal(3, token.Length);
        Assert.Equal("""{"alg":"HS256","typ":"JWT"}""", Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token[0])));
        Assert.Equal("""{"iss":"client","sub":"client","aud":"user","iat":1694585458}""", Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token[1])));
        Assert.Equal(HMACSHA256.HashData("secret"u8, Encoding.ASCII.GetBytes($"{token[0]}.{token[1]}")), WebEncoders.Base64UrlDecode(token[2]));
    }

    [Fact]
    public void KeysAndNames_AreNotWrittenAsText()
        => Assert.DoesNotContain("secret", new TaxBanditsKeys(false, "client", "secret", "user").ToString(), StringComparison.Ordinal);

    private static FakePlaidHandler Handler(string create = null, HttpStatusCode createStatus = HttpStatusCode.OK, string transmit = null, HttpStatusCode transmitStatus = HttpStatusCode.OK)
        => new FakePlaidHandler()
            .Answer(SignIn, """{ "StatusCode": 200, "AccessToken": "token-1", "TokenType": "Bearer", "ExpiresIn": 3600, "Errors": null }""")
            .Answer(Create, create ?? Answer("Created"), createStatus)
            .Answer(Transmit, transmit ?? Answer("Transmitted"), transmitStatus);

    private static string Answer(string status, string errors = "null", string reference = "null")
        => $$"""{ "StatusCode": 200, "StatusName": "Ok", "SubmissionId": "sub-1", "Form941Records": { "SuccessRecords": [{ "SequenceId": "1", "RecordId": "rec-1", "RecordStatus": "{{status}}", "FilingReference": {{reference}}, "Errors": {{errors}} }], "ErrorRecords": null }, "Errors": null }""";

    internal static Task<EFilingResult> SubmitAsync(CalendarTestHarness harness, string filingId, bool isTest = false, string choice = null)
        => harness.RunAsync(async services =>
        {
            var eFiling = services.GetRequiredService<IEFilingService>();

            var request = new EFileSubmissionRequest
            {
                Target = await eFiling.FindTargetAsync(PayrollConstants.FilingEFileTargetType, filingId),
                Format = TaxBanditsConstants.FormatName,
                Transport = TaxBanditsConstants.TransportName,
                IsTest = isTest,
            };

            if (choice is not null)
            {
                request.Options[choice] = bool.TrueString;
            }

            return await eFiling.SubmitAsync(request, _filer);
        });

    internal static Task<EFileSubmission> CheckAsync(CalendarTestHarness harness, string submissionId)
        => harness.RunAsync(async services =>
        {
            var submission = await services.GetRequiredService<IEFileSubmissionManager>().FindByIdAsync(submissionId);

            await services.GetRequiredService<IEFilingService>().CheckAsync(submission);

            return submission;
        });

    internal static async Task<string> PrepareAsync(CalendarTestHarness harness, bool hasPin = true)
    {
        var employerId = (await PayrollFilingsTests.SeedAsync(harness)).Setup.EmployerId;

        return await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(employerId);
            var complete = TaxBanditsReturnWriterTests.Employer();

            employer.TaxId = complete.TaxId;
            employer.SignatoryName = complete.SignatoryName;
            employer.ContactName = complete.ContactName;
            employer.ContactEmail = complete.ContactEmail;
            employer.ContactPhone = complete.ContactPhone;
            employer.Address = complete.Address;
            employer.Put(new TaxBanditsEmployerSettings { BusinessType = "CORP", SignerTitle = "PRESIDENT", Pin = hasPin ? Protect(services, Pin) : null });
            await employers.UpdateAsync(employer);

            return (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, UnitedStatesTaxForms.Form941, 2026, 4, _filer)).Filing.ItemId;
        });
    }

    internal static string Protect(IServiceProvider services, string value)
        => services.GetRequiredService<IDataProtectionProvider>().CreateProtector(TaxBanditsConstants.ProtectionPurpose).Protect(value);

    internal static async Task<CalendarTestHarness> CreateHarnessAsync(FakePlaidHandler handler, bool hasKeys = true, Func<DateTime> now = null)
        => await PayrollFilingsTests.CreateHarnessAsync(services =>
        {
            var clock = new Mock<IClock>();

            clock.SetupGet(value => value.UtcNow).Returns(now ?? (() => _now));
            services.AddSingleton(clock.Object);
            services.AddSingleton<ILocalClock>(new CrestApps.OrchardCore.Tests.Doubles.FixedOffsetLocalClock(() => _now, TimeSpan.Zero));
            services.AddTaxReturnsCore();
            services.AddEFilingCore();
            services.AddPayrollFileLayoutsCore();
            services.AddScoped<ICatalogEntryHandler<EFileSubmission>, EFileSubmissionHandler>();
            services.AddEFileTargetProvider<PayrollFilingEFileTargetProvider>();
            services.AddEFileFormat<PayrollFilingJsonEFileFormat>();
            services.Configure<AdminOptions>(options => options.AdminUrlPrefix = "Admin");
            services.AddMemoryCache();
            services.AddSingleton<IHttpClientFactory>(new FakeHttpClientFactory(handler));
            services.AddScoped<TaxBanditsKeysReader>();
            services.AddScoped<TaxBanditsClient>();
            services.AddScoped<TaxBanditsRecipientReader>();
            services.AddScoped<TaxBanditsStatementSender>();
            services.AddScoped<TaxBanditsCorrectionReader>();
            services.AddScoped<TaxBanditsStateDetailReader>();
            services.AddEFileFormat<TaxBanditsEFileFormat>();
            services.AddEFileTransport<TaxBanditsEFileTransport>();
            services.AddTaxBanditsStateCopies();
            services.AddSingleton(provider =>
            {
                TaxBanditsKeySet Keys(string client) => new() { ClientId = client, ClientSecret = Protect(provider, "secret"), UserToken = Protect(provider, "user") };

                var site = new SiteSettings();
                var siteService = new Mock<ISiteService>();

                if (hasKeys)
                {
                    site.Put(new TaxBanditsSettings { Live = Keys("live"), Sandbox = Keys("sandbox") });
                }

                siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

                return siteService.Object;
            });
        });
}
