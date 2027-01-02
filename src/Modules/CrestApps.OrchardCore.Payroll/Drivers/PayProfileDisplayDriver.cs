using System.Globalization;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Teams.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows of the pay profile list and the pay profile editor: the profile, the tax id (only its last characters show),
/// the home address, the election history with a new election, and the net pay split.
/// </summary>
internal sealed class PayProfileDisplayDriver : DisplayDriver<EmployeePayProfile>
{
    private static readonly LocalizationSource _payProfileSource = LocalizationSource.Create<PayProfileDisplayDriver>("Pay profile");
    private static readonly LocalizationSource _taxIDSource = LocalizationSource.Create<PayProfileDisplayDriver>("Tax ID");
    private static readonly LocalizationSource _whereTheCostGoesSource = LocalizationSource.Create<PayProfileDisplayDriver>("Where the cost goes");
    private static readonly LocalizationSource _homeAddressSource = LocalizationSource.Create<PayProfileDisplayDriver>("Home address");
    private static readonly LocalizationSource _stateTaxesSource = LocalizationSource.Create<PayProfileDisplayDriver>("State insurance and programs");
    private static readonly LocalizationSource _taxElectionsSource = LocalizationSource.Create<PayProfileDisplayDriver>("Tax elections");
    private static readonly LocalizationSource _newTaxElectionSource = LocalizationSource.Create<PayProfileDisplayDriver>("New tax election");
    private static readonly LocalizationSource _netPaySource = LocalizationSource.Create<PayProfileDisplayDriver>("Net pay");

    private const int BlankDistributionRows = 2;

    private readonly IPayProfileService _profiles;
    private readonly IPayrollScopeService _scope;
    private readonly EmployerStore _employers;
    private readonly IPayScheduleManager _schedules;
    private readonly IStaffDirectory _staff;
    private readonly IAddressEditorService _addressEditor;
    private readonly IShapeFactory _shapeFactory;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IncomeTaxElectionOptions _registeredElections;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly PayProfileEditTracker _tracker;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PayProfileDisplayDriver(
        IPayProfileService profiles,
        IPayrollScopeService scope,
        EmployerStore employers,
        IPayScheduleManager schedules,
        IStaffDirectory staff,
        IAddressEditorService addressEditor,
        IShapeFactory shapeFactory,
        IServiceProvider services,
        IHttpContextAccessor httpContextAccessor,
        IOptions<IncomeTaxElectionOptions> elections,
        IStringLocalizerFactory localizerFactory,
        PayProfileEditTracker tracker,
        IClock clock,
        IStringLocalizer<PayProfileDisplayDriver> stringLocalizer)
    {
        _profiles = profiles;
        _scope = scope;
        _employers = employers;
        _schedules = schedules;
        _staff = staff;
        _addressEditor = addressEditor;
        _shapeFactory = shapeFactory;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        _registeredElections = elections.Value;
        _localizerFactory = localizerFactory;
        _tracker = tracker;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(EmployeePayProfile profile, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("EmployeePayProfile_Fields_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("EmployeePayProfile_Tags_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("EmployeePayProfile_Buttons_SummaryAdmin", profile).Location("Actions:5"),
            View("EmployeePayProfile_ActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:10"));
    }

    public override async Task<IDisplayResult> EditAsync(EmployeePayProfile profile, BuildEditorContext context)
    {
        // My Pay: the person's own elections and net pay split, nothing else of the profile.
        if (context.GroupId == PayrollConstants.MyPayEditorGroup)
        {
            return Combine(
                await ElectionsAsync(profile, new PayProfileElectionsViewModel { NewEffectiveFrom = await TodayAsync() }, PayrollConstants.MyPayEditorGroup),
                (await DistributionAsync(profile, null)).OnGroup(PayrollConstants.MyPayEditorGroup));
        }

        return Combine(
            await MainAsync(profile, context.IsNew),
            await AddressAsync(profile, await _addressEditor.BuildAsync(profile.HomeAddress, AddressOptions(profile.HomeAddress?.Country)), null),
            await ElectionsAsync(profile, new PayProfileElectionsViewModel()),
            await DistributionAsync(profile, null));
    }

    public override async Task<IDisplayResult> UpdateAsync(EmployeePayProfile profile, UpdateEditorContext context)
    {
        if (context.GroupId == PayrollConstants.MyPayEditorGroup)
        {
            var (typedElections, typedRows) = await UpdateElectionsAndDistributionAsync(profile, context, isOwn: true);

            return Combine(
                await ElectionsAsync(profile, typedElections, PayrollConstants.MyPayEditorGroup),
                (await DistributionAsync(profile, typedRows)).OnGroup(PayrollConstants.MyPayEditorGroup));
        }

        var model = new PayProfileViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (context.IsNew)
        {
            profile.StaffMemberId = model.StaffMemberId;
        }

        profile.PayScheduleId = string.IsNullOrEmpty(model.PayScheduleId) ? null : model.PayScheduleId;
        profile.WorkerType = Enum.TryParse<PayWorkerType>(model.WorkerType, out var workerType) ? workerType : PayWorkerType.Employee;
        profile.OvertimeStatus = Enum.TryParse<OvertimeStatus>(model.OvertimeStatus, out var overtime) ? overtime : OvertimeStatus.NonExempt;
        profile.Tipped = model.Tipped;
        profile.BackupWithholding = model.BackupWithholding;
        profile.WithholdFromFirstPayment = model.WithholdFromFirstPayment;
        profile.UnemploymentJurisdiction = string.IsNullOrWhiteSpace(model.UnemploymentJurisdiction) ? null : model.UnemploymentJurisdiction;
        profile.ExemptPrograms = [.. (model.ExemptPrograms ?? []).Where(program => !string.IsNullOrWhiteSpace(program))];
        profile.Status = Enum.TryParse<PayProfileStatus>(model.Status, out var status) ? status : PayProfileStatus.Active;
        profile.LegalName = model.LegalName;
        profile.WorkSiteTeamId = string.IsNullOrEmpty(model.WorkSiteTeamId) ? null : model.WorkSiteTeamId;
        profile.RetroPayFrom = model.RetroPayFrom;
        profile.DefaultAllocation = new PayInputAllocation
        {
            DepartmentTeamId = string.IsNullOrEmpty(model.DepartmentTeamId) ? null : model.DepartmentTeamId,
            SiteTeamId = profile.WorkSiteTeamId,
            ActivityCode = string.IsNullOrWhiteSpace(model.ActivityCode) ? null : model.ActivityCode.Trim(),
            Job = string.IsNullOrWhiteSpace(model.Job) ? null : model.Job.Trim(),
        };

        if (model.RemoveTaxId)
        {
            await _profiles.SetTaxIdAsync(profile, null);
            _tracker.Changes.Add(PayProfileChangeKind.TaxIdChanged);
        }
        else if (!string.IsNullOrWhiteSpace(model.TaxId) && RefusesTaxId(string.IsNullOrEmpty(profile.EmployerId) ? null : await _employers.FindByIdAsync(profile.EmployerId), model.TaxId))
        {
            // A Canadian SIN carries a check digit: a typo is caught here rather than on the T4.
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TaxId), S["The social insurance number isn't valid: check its nine digits."]);
        }
        else if (!string.IsNullOrWhiteSpace(model.TaxId))
        {
            await _profiles.SetTaxIdAsync(profile, model.TaxId);
            _tracker.Changes.Add(PayProfileChangeKind.TaxIdChanged);
        }

        var address = new PayProfileAddressViewModel();

        await context.Updater.TryUpdateModelAsync(address, Prefix + "Address");

        address.Address ??= new AddressEditorViewModel();

        foreach (var removed in address.RemovedResidences ?? [])
        {
            if (DateOnly.TryParseExact(removed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                profile.Residences = [.. (profile.Residences ?? []).Where(residence => residence.FirstDay != day)];
            }
        }

        if (!address.Address.HasAnyValue())
        {
            profile.HomeAddress = null;
            profile.Residences = [];
        }
        else
        {
            var result = await _addressEditor.ValidateAsync(address.Address, context.Updater.ModelState, $"{Prefix}Address.{nameof(address.Address)}", AddressOptions(address.Address.Country));

            if (result.IsValid)
            {
                profile.MoveTo(result.Address, address.MovedOn);
                address.MovedOn = null;
            }
        }

        await _addressEditor.PopulateAsync(address.Address, AddressOptions(address.Address.Country));

        var (elections, typedDistribution) = await UpdateElectionsAndDistributionAsync(profile, context, isOwn: false);

        return Combine(
            await MainAsync(profile, context.IsNew),
            await AddressAsync(profile, address.Address, address.MovedOn),
            await ElectionsAsync(profile, elections),
            await DistributionAsync(profile, typedDistribution));
    }

    // Reads a new election and the net pay split, shared by the profile page and My Pay. Returns what to show again.
    private async Task<(PayProfileElectionsViewModel Elections, IList<NetPayRowViewModel> Rows)> UpdateElectionsAndDistributionAsync(EmployeePayProfile profile, UpdateEditorContext context, bool isOwn)
    {
        var elections = new PayProfileElectionsViewModel();

        await context.Updater.TryUpdateModelAsync(elections, Prefix + "Elections");

        if (!string.IsNullOrWhiteSpace(elections.NewJurisdiction))
        {
            if (elections.NewEffectiveFrom is { } from)
            {
                var jurisdiction = elections.NewJurisdiction.Trim().ToUpperInvariant();
                var fields = (await CertificatesAsync()).For(jurisdiction)?.Fields ?? [];
                var errors = context.Updater.ModelState.ErrorCount;
                var values = ReadElectionValues(fields.Where(field => !isOwn || !field.ByPayer), elections.NewValues, context);

                // What the employer keeps on a certificate isn't the person's to change: their new one has it too.
                if (isOwn)
                {
                    foreach (var (name, value) in ValuesByPayer(profile, jurisdiction, fields))
                    {
                        values[name] = value;
                    }
                }

                // A value that can't be read keeps the election out, and the typed values on the form.
                if (context.Updater.ModelState.ErrorCount == errors)
                {
                    profile.Elections.Add(new TaxElection
                    {
                        Jurisdiction = jurisdiction,
                        EffectiveFrom = from,
                        Values = values,
                        EnteredBy = _httpContextAccessor.HttpContext?.User?.Identity?.Name,
                        EnteredUtc = _clock.UtcNow,
                    });
                    _tracker.Changes.Add(PayProfileChangeKind.ElectionAdded);
                    elections = new PayProfileElectionsViewModel();
                }
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix + "Elections", nameof(elections.NewEffectiveFrom), S["Give the day the election starts."]);
            }
        }

        var distribution = new PayProfileDistributionViewModel();

        await context.Updater.TryUpdateModelAsync(distribution, Prefix + "Distribution");

        var rows = ReadDistribution(distribution.Rows, context);

        if (!rows.SequenceEqual(profile.Distribution, NetPayRowComparer.Instance))
        {
            _tracker.Changes.Add(PayProfileChangeKind.DistributionChanged);
        }

        profile.Distribution = rows;

        return (elections, distribution.Rows);
    }

    // The values the employer entered on the latest certificate of a jurisdiction.
    private static Dictionary<string, string> ValuesByPayer(EmployeePayProfile profile, string jurisdiction, IEnumerable<ElectionField> fields)
    {
        var latest = profile.ElectionOn(jurisdiction, DateOnly.MaxValue)?.Values;

        return latest is null
            ? []
            : fields.Where(field => field.ByPayer && latest.ContainsKey(field.Name)).ToDictionary(field => field.Name, field => latest[field.Name], StringComparer.Ordinal);
    }

    // The certificates used today, with the fields of jurisdictions that have none.
    private async Task<IncomeTaxElectionOptions> CertificatesAsync()
        => _services.GetService<IIncomeTaxCertificateManager>() is { } manager ? await manager.GetElectionsAsync(await TodayAsync()) : _registeredElections;

    // The certificates as the person sees them: without what the employer enters.
    private static ElectionFieldSet ForThePerson(ElectionFieldSet set)
        => Only(set, field => !field.ByPayer);

    private static ElectionFieldSet Only(ElectionFieldSet set, Func<ElectionField, bool> keep)
    {
        var own = new ElectionFieldSet { Jurisdiction = set.Jurisdiction, DisplayName = set.DisplayName, ExemptionEnds = set.ExemptionEnds };

        foreach (var field in set.Fields.Where(keep))
        {
            own.Fields.Add(field);
        }

        return own;
    }

    // The certificates of states without an agreement on the site don't ask for a certificate of nonresidence. The one of any
    // state (US-*) does, since an agreement can be added for it.
    private async Task<IList<ElectionFieldSet>> WithAgreementsAsync(IList<ElectionFieldSet> sets)
    {
        if (_services.GetService<IIncomeTaxReciprocityManager>() is not { } manager || !sets.Any(set => set.Fields.Any(IsCertificate)))
        {
            return sets;
        }

        var states = await manager.GetStatesOfWorkAsync();

        return [.. sets.Select(set => set.Jurisdiction.EndsWith('*') || states.Contains(set.Jurisdiction) ? set : Only(set, field => !IsCertificate(field)))];

        static bool IsCertificate(ElectionField field)
            => field.Name == IncomeTaxReciprocity.CertificateFieldName;
    }

    // Today in the site's or the user's time zone: the default first day of an election typed in My Pay.
    private async Task<DateOnly> TodayAsync()
        => _services.GetService<ILocalClock>() is { } localClock
            ? DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime)
            : DateOnly.FromDateTime(_clock.UtcNow);

    /// <summary>
    /// Reads the typed values of an election: whole numbers and amounts with a dot for decimals, yes or no, a choice.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="typed">The typed values.</param>
    /// <param name="context">The editor context, for errors; or <see langword="null"/>.</param>
    /// <returns>The values to keep.</returns>
    internal Dictionary<string, string> ReadElectionValues(IEnumerable<ElectionField> fields, IDictionary<string, string> typed, UpdateEditorContext context)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            var value = typed is not null && typed.TryGetValue(field.Name, out var raw) ? raw?.Trim() : null;

            switch (field.Kind)
            {
                case ElectionFieldKind.Boolean:
                    values[field.Name] = (value is "true" or "on" or "True").ToString(CultureInfo.InvariantCulture).ToLowerInvariant();
                    continue;
                case ElectionFieldKind.Integer when !string.IsNullOrEmpty(value) && !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                case ElectionFieldKind.Amount when !string.IsNullOrEmpty(value) && !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _):
                    context?.Updater.ModelState.AddModelError(Prefix + "Elections", nameof(PayProfileElectionsViewModel.NewValues), S["{0} needs a number, with a dot for decimals.", _localizerFactory.Localize(field.Label).Value]);
                    continue;
                case ElectionFieldKind.Date when !string.IsNullOrEmpty(value) && !DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _):
                    context?.Updater.ModelState.AddModelError(Prefix + "Elections", nameof(PayProfileElectionsViewModel.NewValues), S["{0} needs a date.", _localizerFactory.Localize(field.Label).Value]);
                    continue;
                case ElectionFieldKind.Choice when !string.IsNullOrEmpty(value) && field.Choices.All(choice => choice.Value != value):
                    context?.Updater.ModelState.AddModelError(Prefix + "Elections", nameof(PayProfileElectionsViewModel.NewValues), S["Choose one of the choices of {0}.", _localizerFactory.Localize(field.Label).Value]);
                    continue;
            }

            if (!string.IsNullOrEmpty(value))
            {
                values[field.Name] = value;
            }
        }

        return values;
    }

    /// <summary>
    /// Reads the typed rows of the net pay split; an empty row is dropped.
    /// </summary>
    /// <param name="rows">The typed rows.</param>
    /// <param name="context">The editor context, for errors; or <see langword="null"/>.</param>
    /// <returns>The rows.</returns>
    internal List<NetPayRow> ReadDistribution(IEnumerable<NetPayRowViewModel> rows, UpdateEditorContext context)
    {
        var result = new List<NetPayRow>();

        foreach (var row in rows ?? [])
        {
            if (row is null || (string.IsNullOrEmpty(row.Method) && string.IsNullOrEmpty(row.BankAccountId)))
            {
                continue;
            }

            var method = Enum.TryParse<NetPayMethod>(row.Method, out var parsed) ? parsed : NetPayMethod.BankAccount;
            var split = Enum.TryParse<NetPaySplit>(row.Split, out var parsedSplit) ? parsedSplit : NetPaySplit.Remainder;
            var item = new NetPayRow
            {
                Method = method,
                BankAccountId = method == NetPayMethod.BankAccount ? row.BankAccountId : null,
                Split = split,
            };

            if (split != NetPaySplit.Remainder)
            {
                if (decimal.TryParse(row.Value?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                {
                    if (split == NetPaySplit.Amount)
                    {
                        item.Amount = number;
                    }
                    else
                    {
                        item.Percent = number;
                    }
                }
                else
                {
                    context?.Updater.ModelState.AddModelError(Prefix + "Distribution", nameof(PayProfileDistributionViewModel.Rows), S["An amount or a percent row needs a number, with a dot for decimals."]);
                }
            }

            result.Add(item);
        }

        return result;
    }

    private async Task<CombinedResult> MainAsync(EmployeePayProfile profile, bool isNew)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var manage = await _scope.GetScopeAsync(user, PayrollPermissions.ManagePayProfiles);
        var schedules = await _schedules.GetAllAsync();
        var teams = _services.GetService<PayrollTeamsFeature>() is not null && _services.GetService<ITeamManager>() is { } teamManager ? (await teamManager.ListTreeAsync()).Select(item => item.Team).ToList() : [];
        IReadOnlyDictionary<string, string> staffNames = string.IsNullOrEmpty(profile.StaffMemberId) ? new Dictionary<string, string>() : await _staff.GetNamesAsync([profile.StaffMemberId]);
        var blockers = isNew ? [] : await _profiles.GetBlockersAsync(profile);
        var same = isNew ? [] : await _profiles.FindSameTaxIdAsync(profile);
        IReadOnlyDictionary<string, string> sameNames = same.Count == 0 ? new Dictionary<string, string>() : await _staff.GetNamesAsync(same.Where(item => manage.Allows(item.EmployerId)).Select(item => item.StaffMemberId));
        var canReveal = !isNew && profile.TaxId is { HasValue: true } && await _scope.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds, profile.EmployerId);
        IList<SelectListItem> staffOptions = [];

        if (isNew && string.IsNullOrEmpty(profile.StaffMemberId))
        {
            staffOptions = [.. (await _staff.SearchAsync(null, take: 500)).OrderBy(staff => staff.DisplayName, StringComparer.CurrentCultureIgnoreCase).Select(staff => new SelectListItem(staff.DisplayName, staff.ItemId))];
        }

        var (states, programs) = await StateTaxChoicesAsync(profile);

        void Populate(PayProfileViewModel model)
        {
            model.IsNew = isNew;
            model.ProfileId = profile.ItemId;
            model.StaffMemberId = profile.StaffMemberId;
            model.StaffName = staffNames.GetValueOrDefault(profile.StaffMemberId ?? string.Empty);
            model.StaffMembers = staffOptions;
            model.PayScheduleId = profile.PayScheduleId;
            model.WorkerType = profile.WorkerType.ToString();
            model.OvertimeStatus = profile.OvertimeStatus.ToString();
            model.Tipped = profile.Tipped;
            model.BackupWithholding = profile.BackupWithholding;
            model.WithholdFromFirstPayment = profile.WithholdFromFirstPayment;
            model.UnemploymentJurisdiction = profile.UnemploymentJurisdiction;
            model.ExemptPrograms = [.. profile.ExemptPrograms ?? []];
            model.UnemploymentStates = states;
            model.Programs = programs;
            model.Status = profile.Status.ToString();
            model.LegalName = profile.LegalName;
            model.WorkSiteTeamId = profile.WorkSiteTeamId;
            model.RetroPayFrom = profile.RetroPayFrom;
            model.DepartmentTeamId = profile.DefaultAllocation?.DepartmentTeamId;
            model.ActivityCode = profile.DefaultAllocation?.ActivityCode;
            model.Job = profile.DefaultAllocation?.Job;
            model.TaxIdHint = profile.TaxId is { HasValue: true } ? profile.TaxId.ToString() : null;
            model.CanRevealTaxId = canReveal;
            model.SameTaxIdStaff = SameTaxIdLabels(same, manage, sameNames, S["another pay profile"]);
            model.Schedules = [.. schedules.Where(schedule => schedule.Enabled || schedule.ItemId == profile.PayScheduleId).Select(schedule => new SelectListItem(schedule.Name, schedule.ItemId, schedule.ItemId == profile.PayScheduleId))];
            model.Teams = [.. teams.Select(team => new SelectListItem(team.Name, team.ItemId))];
            model.Blockers = blockers;
        }

        return Combine(
            Initialize<PayProfileViewModel>("PayProfileFields_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_payProfileSource, "10")),
            Initialize<PayProfileViewModel>("PayProfileTaxId_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_taxIDSource, "20")),
            Initialize<PayProfileViewModel>("PayProfileAllocation_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_whereTheCostGoesSource, "30")),
            // Left out by a condition, not by null: combined results can't hold one, and the cards after it would be lost.
            Initialize<PayProfileViewModel>("PayProfileStateTaxes_Edit", Populate)
                .RenderWhen(() => Task.FromResult(states.Count > 0 || programs.Count > 0))
                .Location(l => l.Zone("Content", "4").Card(_stateTaxesSource, "45")));
    }

    // The states the employer is registered in, for unemployment insurance, and the programs of their rules a person can be
    // exempt from; with what the profile already has.
    private async Task<(IList<SelectListItem> States, IList<SelectListItem> Programs)> StateTaxChoicesAsync(EmployeePayProfile profile)
    {
        var employer = string.IsNullOrEmpty(profile.EmployerId) ? null : await _employers.FindByIdAsync(profile.EmployerId);
        var states = (employer?.Registrations ?? [])
            .Select(registration => registration.Jurisdiction)
            .Append(profile.UnemploymentJurisdiction)
            .Where(jurisdiction => jurisdiction?.StartsWith("US-", StringComparison.OrdinalIgnoreCase) == true && jurisdiction.Split('-').Length == 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();
        var names = await StateTaxPrograms.NamesAsync(_services.GetService<IIncomeTaxRuleManager>(), states);

        foreach (var program in profile.ExemptPrograms ?? [])
        {
            names.TryAdd(program, program);
        }

        return (
            [.. states.Select(state => new SelectListItem(state, state))],
            [.. names.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new SelectListItem(pair.Key == pair.Value ? pair.Key : $"{pair.Value} ({pair.Key})", pair.Key))]);
    }

    /// <summary>
    /// Names the other profiles with the same tax id: by the person's name at the employers the user manages the
    /// profiles of, and only as another pay profile elsewhere, so a clerk can't confirm another employer's employee's
    /// number by guessing it.
    /// </summary>
    /// <param name="same">The other profiles with the same tax id.</param>
    /// <param name="manage">The employers the user manages the profiles of.</param>
    /// <param name="names">The names of the staff members of those profiles.</param>
    /// <param name="elsewhere">What a profile elsewhere is called.</param>
    /// <returns>The labels.</returns>
    internal static List<string> SameTaxIdLabels(IEnumerable<EmployeePayProfile> same, PayrollScope manage, IReadOnlyDictionary<string, string> names, string elsewhere)
    {
        var labels = new List<string>();
        var hidden = false;

        foreach (var profile in same)
        {
            if (manage.Allows(profile.EmployerId))
            {
                labels.Add(names.GetValueOrDefault(profile.StaffMemberId ?? string.Empty, profile.StaffMemberId));
            }
            else
            {
                hidden = true;
            }
        }

        if (hidden)
        {
            labels.Add(elsewhere);
        }

        return labels;
    }

    private async Task<ShapeResult> AddressAsync(EmployeePayProfile profile, AddressEditorViewModel address, DateOnly? movedOn)
    {
        var editor = await _shapeFactory.CreateAddressEditorAsync(address, $"{Prefix}Address.{nameof(PayProfileAddressViewModel.Address)}");

        return Initialize<PayProfileAddressViewModel>("PayProfileAddress_Edit", model =>
        {
            model.Address = address;
            model.AddressEditor = editor;
            model.MovedOn = movedOn;
            model.Residences = [.. (profile.Residences ?? []).OrderByDescending(residence => residence.FirstDay)];
        }).Location(l => l.Zone("Content", "3").Card(_homeAddressSource, "40"));
    }

    /// <summary>
    /// Gets whether a tax id entered for a person of an employer is refused: a social insurance number that fails its
    /// check digit, for an employer whose country pack is Canada's or that is registered with the CRA.
    /// </summary>
    /// <param name="employer">The employer, or <see langword="null"/>.</param>
    /// <param name="taxId">The tax id entered.</param>
    /// <returns>Whether it is refused.</returns>
    public static bool RefusesTaxId(Employer employer, string taxId)
        => employer is not null
            && (string.Equals(employer.CountryPack, "CA", StringComparison.OrdinalIgnoreCase)
                || employer.Registrations.Any(registration => string.Equals(registration.Jurisdiction, "CA", StringComparison.OrdinalIgnoreCase)))
            && !CanadaSin.IsValid(taxId);

    private async Task<CombinedResult> ElectionsAsync(EmployeePayProfile profile, PayProfileElectionsViewModel typed, string group = null)
    {
        var employer = string.IsNullOrEmpty(profile.EmployerId) ? null : await _employers.FindByIdAsync(profile.EmployerId);
        var jurisdictions = (employer?.Registrations ?? []).Select(registration => registration.Jurisdiction)
            .Concat(profile.Elections.Select(election => election.Jurisdiction))
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var isOwn = group is not null;
        var shown = typed.NewJurisdiction ?? jurisdictions.FirstOrDefault() ?? "*";
        var certificates = await CertificatesAsync();
        var fieldSet = certificates.For(shown);

        // What the employer entered stays on a new certificate until they change it there.
        var kept = isOwn
            ? []
            : certificates.FieldSets
                .Select(set => (set.Jurisdiction, Values: ValuesByPayer(profile, set.Jurisdiction, set.Fields)))
                .Where(set => set.Values.Count > 0)
                .GroupBy(set => set.Jurisdiction, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(set => set.Key, set => set.First().Values, StringComparer.OrdinalIgnoreCase);

        if (fieldSet is not null && isOwn)
        {
            fieldSet = ForThePerson(fieldSet);
        }

        var fieldSets = await WithAgreementsAsync(isOwn ? [.. certificates.FieldSets.Select(ForThePerson)] : certificates.FieldSets);

        fieldSet = fieldSet is null ? null : (await WithAgreementsAsync([fieldSet]))[0];

        var today = await TodayAsync();
        var ending = EndingExemptions(profile, certificates, today);

        void Populate(PayProfileElectionsViewModel model)
        {
            model.NewJurisdiction = typed.NewJurisdiction;
            model.NewEffectiveFrom = typed.NewEffectiveFrom;
            model.NewValues = typed.NewValues is { Count: > 0 } values ? values : kept.GetValueOrDefault(shown) ?? new(StringComparer.Ordinal);
            model.KeptValues = kept;
            model.History = [.. profile.Elections
                .OrderBy(election => election.Jurisdiction)
                .ThenByDescending(election => election.EffectiveFrom)
                .ThenByDescending(election => election.EnteredUtc)
                .Select(election => new PayProfileElectionRow(election, ElectionText(election, certificates)))];
            model.Jurisdictions = jurisdictions;
            model.Fields = fieldSet?.Fields ?? [];
            model.FieldSets = fieldSets;
            model.EndingExemptions = ending;
        }

        var history = Initialize<PayProfileElectionsViewModel>("PayProfileElections_Edit", Populate)
            .Prefix(Prefix + "Elections")
            .Location(l => l.Zone("Content", "5").Card(_taxElectionsSource, "50"));
        var added = Initialize<PayProfileElectionsViewModel>("PayProfileNewElection_Edit", Populate)
            .Prefix(Prefix + "Elections")
            .Location(l => l.Zone("Content", "5").Card(_newTaxElectionSource, "55"));

        return group is null ? Combine(history, added) : Combine(history.OnGroup(group), added.OnGroup(group));
    }

    // What an election says, in the words of its own jurisdiction's certificate: states name the same field differently.
    private string ElectionText(TaxElection election, IncomeTaxElectionOptions certificates)
    {
        var fields = certificates.For(election.Jurisdiction)?.Fields ?? [];

        return string.Join(" · ", election.Values.Select(value =>
        {
            var field = fields.FirstOrDefault(field => string.Equals(field.Name, value.Key, StringComparison.Ordinal));
            var choice = field?.Choices.FirstOrDefault(choice => string.Equals(choice.Value, value.Value, StringComparison.Ordinal)).Label;
            var text = value.Value switch
            {
                "true" => S["Yes"].Value,
                "false" => S["No"].Value,
                _ => choice is null ? value.Value : _localizerFactory.Localize(choice).Value,
            };

            return $"{(field is null ? value.Key : _localizerFactory.Localize(field.Label).Value)}: {text}";
        }));
    }

    /// <summary>
    /// Finds the claims to be exempt that lapse: the election in effect claims it, and its last day is this year or past.
    /// From January 1 there are about six weeks to ask the person for a new form.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="elections">The certificates, for the day a claim ends.</param>
    /// <param name="today">Today.</param>
    /// <returns>The claims, by jurisdiction.</returns>
    internal static IList<(string Jurisdiction, DateOnly LastDay, bool Ended)> EndingExemptions(EmployeePayProfile profile, IncomeTaxElectionOptions elections, DateOnly today)
        => [.. (profile.Elections ?? [])
            .Select(election => election.Jurisdiction)
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .Select(jurisdiction => (Jurisdiction: jurisdiction, Election: profile.ElectionOn(jurisdiction, today)))
            .Where(item => item.Election?.Values?.GetValueOrDefault("Exempt") == "true")
            .Select(item => (item.Jurisdiction, LastDay: elections.For(item.Jurisdiction)?.ExemptionEndsOn(item.Election.EffectiveFrom)))
            .Where(item => item.LastDay is { } last && last.Year <= today.Year)
            .Select(item => (item.Jurisdiction, item.LastDay.Value, item.LastDay < today))];

    private async Task<ShapeResult> DistributionAsync(EmployeePayProfile profile, IList<NetPayRowViewModel> typed)
    {
        IList<SelectListItem> accounts = [];

        if (!string.IsNullOrEmpty(profile.StaffMemberId) && _services.GetService<IBankAccountManager>() is { } bankAccounts)
        {
            accounts = [.. (await bankAccounts.ListByOwnersAsync([new PartyRef(StaffConstants.PartyKind, profile.StaffMemberId)]))
                .Select(account => new SelectListItem($"{account.Name} ({account.Status})", account.ItemId))];
        }

        return Initialize<PayProfileDistributionViewModel>("PayProfileDistribution_Edit", model =>
        {
            model.BankAccounts = accounts;
            model.Rows = typed ?? [.. profile.Distribution.Select(row => new NetPayRowViewModel
            {
                Method = row.Method.ToString(),
                BankAccountId = row.BankAccountId,
                Split = row.Split.ToString(),
                Value = (row.Split == NetPaySplit.Amount ? row.Amount : row.Percent)?.ToString("0.##", CultureInfo.InvariantCulture),
            })];

            for (var i = 0; i < BlankDistributionRows; i++)
            {
                model.Rows.Add(new NetPayRowViewModel());
            }
        }).Prefix(Prefix + "Distribution").Location(l => l.Zone("Content", "7").Card(_netPaySource, "60"));
    }

    private static AddressEditorOptions AddressOptions(string country)
        => new()
        {
            ShowName = false,
            ShowCompany = false,
            DefaultCountry = string.IsNullOrWhiteSpace(country) ? null : country,
        };

    private sealed class NetPayRowComparer : IEqualityComparer<NetPayRow>
    {
        public static NetPayRowComparer Instance { get; } = new();

        public bool Equals(NetPayRow x, NetPayRow y)
            => x?.Method == y?.Method && x?.BankAccountId == y?.BankAccountId && x?.Split == y?.Split && x?.Amount == y?.Amount && x?.Percent == y?.Percent;

        public int GetHashCode(NetPayRow obj)
            => HashCode.Combine(obj.Method, obj.BankAccountId, obj.Split, obj.Amount, obj.Percent);
    }
}
