using System.Text;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A file past about eight hundred lines has stopped being one thing. Nobody reads it end to end, so a change is
/// made by finding the nearest similar-looking block and copying it, which is how the four duplicated HTTP
/// helpers and the three roll-up implementations in this codebase came to exist.
/// <para>
/// This is a ratchet, not a bar: the files that are already too long are listed with their current size, and the
/// test fails when a listed file grows or a new one crosses the line. Failing on the existing ones would mean
/// either a refactor of each before any unrelated change could land, or the whole rule being suppressed — and a
/// suppressed rule stops anybody noticing the next one.
/// </para>
/// <para>
/// It began with the Contact Center, Telephony and Omnichannel projects and now reads every C# file under
/// <c>src</c> (CQ-10 in <c>docs/engineering/review-2026-11/04-code-quality.md</c>).
/// </para>
/// </summary>
public sealed class FileSizeRatchetTests
{
    /// <summary>
    /// The line count past which a file is expected to be split.
    /// </summary>
    private const int MaximumLines = 800;

    /// <summary>
    /// The files that were already over the line when the ratchet was set, and the size each was at. A file may
    /// shrink freely — lowering its number here is the point — but it may not grow.
    /// </summary>
    private static readonly Dictionary<string, int> _existing = new(StringComparer.OrdinalIgnoreCase)
    {
        ["src/Abstractions/CrestApps.OrchardCore.Dispatch.Abstractions/Models/FieldModels.cs"] = 809,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/DataSourceIndexingService.cs"] = 1384, // raised for main's #1330 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AgenticCommerce.Core/Services/AgentCheckoutService.cs"] = 1389, // lowered in round 5 of PR #1319 and for #1787; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementCommands.cs"] = 835, // from main's #1648-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchFileService.cs"] = 1364, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchReturnService.cs"] = 1419, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Services/BankDebitService.cs"] = 968, // from main's #1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Calendars.Core/Services/DefaultCalendarEventManager.cs"] = 1071, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Carts.Core/Services/CartService.cs"] = 814,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutEngine.cs"] = 1483, // raised for main's #1656-#1665 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultRecurringPlanService.cs"] = 839, // from main's #1582-#1656 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core/Services/DefaultPaymentAuthorizationService.cs"] = 1007, // from main's #1654-#1667 when PR #1319 merged main; lower as it is paid down
        // Existing debt from main's #1389 (Report Builder run on request, sorting, filters), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportDesignDocumentBuilder.cs"] = 1135,
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportQueryEngine.cs"] = 1177,
        ["src/Core/CrestApps.OrchardCore.Scheduling.Core/Services/DefaultAppointmentService.cs"] = 855, // raised for main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs"] = 2085, // raised for main's #1582-#1671 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.TenantHierarchy.Core/Services/TenantHierarchyBroker.cs"] = 1466, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.WorkOrders.Core/Services/WorkOrderService.cs"] = 973, // raised for main's #1582-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultSchedulePlanningService.cs"] = 817, // raised for main's #1343 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Startup.cs"] = 841, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingPayments.cs"] = 1113, // from main's #1655-#1679 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskAriClient.cs"] = 911,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskTelephonyProviderBase.cs"] = 1348,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Providers/EnterpriseInteractionReportProvider.cs"] = 1148,
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/BackgroundTasks/ImportFilesBackgroundTask.cs"] = 1661, // raised for main's #1343 when PR #1319 merged main; lowered in review 4; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/Controllers/AdminController.cs"] = 1686, // lowered in round 5 of PR #1319, raised for main's #1392 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Services/DefaultLocalDncListManager.cs"] = 1259,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Controllers/ActivitiesController.cs"] = 2239,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Reports/EnterpriseActivityReportProvider.cs"] = 891,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/DefaultContactActivityBatchLoader.cs"] = 1367,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/LeadConversionService.cs"] = 906,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs"] = 1498, // raised for main's #1588-#1696 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Products/Services/ProductListingService.cs"] = 1509,
        ["src/Modules/CrestApps.OrchardCore.Recipes/Startup.cs"] = 2190, // raised for main's #1680 when PR #1319 merged main; lower as it is paid down
        // Existing debt from main's #1389 (Report Builder run on request, sorting, filters), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.Reports/Designer/Services/ReportDesignRunner.cs"] = 1230,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeCheckoutPaymentProvider.cs"] = 1135, // raised for main's #1649-#1665 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Telephony/Hubs/TelephonyHub.cs"] = 1237,
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Controllers/ChildTenantsController.cs"] = 977, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Services/ChildTenantManager.cs"] = 1854, // from main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultSavedPaymentMethodChargeService.cs"] = 897, // from main's #1582-#1674 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultTransactionCommandService.cs"] = 2286, // raised for main's #1582-#1674 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/MyWorkController.cs"] = 1037, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/SchedulesController.cs"] = 956, // lowered in round 5 of PR #1319; lower as it is paid down

        // Existing debt from main's #1332 (Payroll, Banking, Approvals, Income Tax, PDF), baselined when PR #1319 merged main;
        // remove as it is paid down. Sizes as of main's #1336, which added index declarations to four of them.
        ["src/Core/CrestApps.OrchardCore.Banking.Core/Disbursements/Services/DisbursementService.cs"] = 959, // raised for main's #1645-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Banking/Checks/Controllers/ChecksController.cs"] = 1181, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Payroll/ViewModels/PayrollViewModels.cs"] = 859, // added for main's #1397 when PR #1319 merged main; split it to remove
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/TaxForms/TaxFormFormulas.cs"] = 855, // added for main's #1371-#1377 when PR #1319 merged main; split it to remove
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/DefaultSubjectActionExecutor.cs"] = 887, // added for main's #1371-#1377 when PR #1319 merged main; split it to remove
        ["src/Core/CrestApps.OrchardCore.Banking.Core/Checks/Services/CheckService.cs"] = 868, // added for main's #1359-#1365 when PR #1319 merged main; split it to remove
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/EFiling.cs"] = 840, // added for main's #1359-#1365 when PR #1319 merged main; split it to remove
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/TaxReturns.cs"] = 943, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Calculation/PayCalculationSteps.cs"] = 1123, // raised for main's #1356 and #1397
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/Garnishments.cs"] = 1069,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayProfileServices.cs"] = 925, // raised for main's #1359-#1365 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunServices.cs"] = 1211, // raised for main's #1359-#1365 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollFilings.cs"] = 998, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/IncomeTaxRules.cs"] = 1118, // raised for main's #1359-#1365 and #1397 when PR #1319 merged main; lower as it is paid down

        // Existing debt from main's #1331 (Invoicing and Billing), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultEstimateCommandService.cs"] = 1166, // raised for main's #1582-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceCommandService.cs"] = 1194, // raised for main's #1582-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs"] = 1128, // raised for main's #1650-#1662 when PR #1319 merged main; lower as it is paid down

        // Existing debt from main's #1330 (help desk), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs"] = 1942, // raised for main's #1582-#1648 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.TimeTracker.Core/Services/DefaultTimeTrackerService.cs"] = 1052, // raised for main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketsController.cs"] = 1750, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalController.cs"] = 970,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Services/DefaultLearnerProgressService.cs"] = 1010, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Learning.Coursework.Core/Services/DefaultSubmissionService.cs"] = 868,
        ["src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Scorm/Scorm2004DataModel.cs"] = 822,
        ["src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiStatementService.cs"] = 951,
        ["src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Validation/XapiStatementValidator.cs"] = 879,
        ["src/Core/CrestApps.OrchardCore.Scheduling.Core/Services/DefaultSchedulingSessionService.cs"] = 843,
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleImportHandler.cs"] = 1231, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Invitations/SurveyInvitationService.cs"] = 1724, // raised for main's #1628 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Qti/QtiItemParser.cs"] = 1244,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyMaintenanceService.cs"] = 1011,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs"] = 2539,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Services/SurveyDefinitionValidator.cs"] = 1099,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/QuestionBanksController.cs"] = 805,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyResponsesController.cs"] = 829,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyRunnerController.cs"] = 1100,
        ["src/Modules/CrestApps.OrchardCore.Surveys/DataSources/SurveysDataSetBase.cs"] = 996,
        // Existing debt from main's #1410-#1555 (AI tools and agents, mailing lists, waivers, Bookings, Memberships and Skills),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Services/DefaultMailingListMemberService.cs"] = 861,
        ["src/Core/CrestApps.OrchardCore.Orders.Core/Models/Order.cs"] = 816, // raised for main's #1656 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Editors/EditorReplay.cs"] = 943, // raised for main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Startup.cs"] = 940, // raised for main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Bookings/Services/BookingService.cs"] = 956, // raised for main's #1582-#1665 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/AI/WorkOrderSettingFields.cs"] = 833,
    };

    [Fact]
    public void NoNewFile_CrossesTheSizeLine_AndNoListedFileGrows()
    {
        // Arrange
        var repositoryRoot = FindRepositoryRoot();
        var violations = new List<string>();

        // Act
        foreach (var (relativePath, lines) in EnumerateSourceFiles(repositoryRoot))
        {
            if (_existing.TryGetValue(relativePath, out var recorded))
            {
                if (lines > recorded)
                {
                    violations.Add($"{relativePath} grew from {recorded} to {lines} lines. Split it rather than adding to it.");
                }

                continue;
            }

            if (lines > MaximumLines)
            {
                violations.Add($"{relativePath} is {lines} lines, over the {MaximumLines}-line limit. Split it, or add it to the ratchet with a reason.");
            }
        }

        // Assert
        Assert.True(violations.Count == 0, BuildMessage(violations));
    }

    [Fact]
    public void EveryRatchetedFile_StillExists_AndIsStillOverTheLine()
    {
        // Arrange
        // A ratchet nobody prunes becomes a list of files that were long in 2026. When one is split or deleted,
        // its entry has to go, or the limit quietly stops applying to that path forever.
        var repositoryRoot = FindRepositoryRoot();
        var actual = EnumerateSourceFiles(repositoryRoot).ToDictionary(file => file.RelativePath, file => file.Lines, StringComparer.OrdinalIgnoreCase);
        var stale = new List<string>();

        // Act
        foreach (var (relativePath, recorded) in _existing)
        {
            if (!actual.TryGetValue(relativePath, out var lines))
            {
                stale.Add($"{relativePath} no longer exists; remove it from the ratchet.");
            }
            else if (lines <= MaximumLines)
            {
                stale.Add($"{relativePath} is now {lines} lines and no longer needs an exception; remove it from the ratchet.");
            }
            else if (lines < recorded)
            {
                stale.Add($"{relativePath} shrank from {recorded} to {lines} lines; lower its recorded size so the gain is locked in.");
            }
        }

        // Assert
        Assert.True(stale.Count == 0, BuildMessage(stale));
    }

    private static string BuildMessage(IReadOnlyList<string> lines)
    {
        var message = new StringBuilder().AppendLine();

        foreach (var line in lines.Order(StringComparer.Ordinal))
        {
            message.Append("    ").AppendLine(line);
        }

        return message.ToString();
    }

    private static IEnumerable<(string RelativePath, int Lines)> EnumerateSourceFiles(string repositoryRoot)
    {
        var scanned = 0;

        foreach (var file in SourceTreeFiles.Enumerate(Path.Combine(repositoryRoot, "src"), "*.cs", IsSkippedDirectory))
        {
            scanned++;

            yield return (
                Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/'),
                File.ReadAllLines(file).Length);
        }

        Assert.True(scanned > 5000, $"Only {scanned} source files were scanned; the scan no longer matches the repository layout.");
    }

    private static bool IsSkippedDirectory(string directory)
        => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) is "node_modules" or "wwwroot";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src"))
                && Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate the repository root from the test assembly location.");
    }
}
