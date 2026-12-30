using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>A person of an employer's quarterly wage file of a state.</summary>
public sealed record StateWageRow(string File, int Year, int Quarter, string EmployerId, string ProfileId, StateWageEmployer Employer, StateWagePerson Person);
