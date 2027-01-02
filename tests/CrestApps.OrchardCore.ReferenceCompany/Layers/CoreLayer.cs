using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Security;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.ReferenceCompany.Layers;

/// <summary>
/// The company itself: its settings, eight roles with a login each, staff and teams, accounts with their contacts, and the
/// customers of the store.
/// </summary>
internal sealed class CoreLayer : ReferenceLayer
{
    public override string Name => ReferenceLayers.Core;

    public override IReadOnlyList<string> Requires => [];

    public override IReadOnlyList<string> Features =>
    [
        "OrchardCore.Roles",
        "OrchardCore.Users",
        "OrchardCore.Email",
        "OrchardCore.Sms",
        "OrchardCore.Notifications",
        "OrchardCore.AuditTrail",
        StaffConstants.Features.Staff,
        TeamsConstants.Features.Teams,
        AccountsConstants.Feature,
        AccountsConstants.MembersFeature,
        AccountsConstants.TeamFeature,
        AccountsConstants.LocationsFeature,
        B2BAccountsConstants.Feature,
        CustomersConstants.Features.Customers,
        OmnichannelConstants.Features.Managements,
        OmnichannelConstants.Features.Crm,
    ];

    public override async Task SeedAsync(ReferenceSeedContext context)
    {
        await context.InTenantAsync(services => OrchardTestHost.RunHarvestedRecipeAsync(services, "OmnichannelCrmStarter"));

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = "Settings",
                ["SiteName"] = ReferenceCompanyOptions.CompanyName,
                ["TimeZoneId"] = ReferenceCompanyOptions.TimeZone,
            },
            new JsonObject
            {
                ["name"] = "Roles",
                ["Roles"] = ReferenceSeedContext.Array(context.Tables.ReadJson("roles").AsArray().Select(role => new JsonObject
                {
                    ["Name"] = role["name"].DeepClone(),
                    ["Description"] = role["description"].DeepClone(),
                    ["Permissions"] = role["permissions"].DeepClone(),
                })),
            });

        await context.InTenantAsync(services => CreateLoginsAsync(services, context.Tables));

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = TeamsConstants.RecipeStepName,
                ["Teams"] = ReferenceSeedContext.Array(context.Tables["teams"].Select(team => new JsonObject
                {
                    ["itemId"] = ReferenceId.For("team", team.Key),
                    ["name"] = team["name"],
                    ["kind"] = team["kind"],
                    ["parentId"] = team["parent"] is { } parent ? ReferenceId.For("team", parent) : null,
                    ["description"] = team["description"],
                    ["timeZoneId"] = ReferenceCompanyOptions.TimeZone,
                    ["enabled"] = true,
                })),
            },
            new JsonObject
            {
                ["name"] = StaffConstants.RecipeStepName,
                ["Staff"] = ReferenceSeedContext.Array(context.Tables["staff"].Select((row, index) => CreateStaff(context.Tables, row, index))),
            });

        await context.RunStepsAsync(
            new JsonObject
            {
                ["name"] = "Accounts",
                ["Accounts"] = ReferenceSeedContext.Array(context.Tables["accounts"].Select(CreateAccount)),
                ["Records"] = ReferenceSeedContext.Array(context.Tables["contacts"].Select(CreateContact)),
            },
            new JsonObject
            {
                ["name"] = CustomersConstants.Recipes.Customers,
                ["Customers"] = ReferenceSeedContext.Array(context.Tables["customers"].Select(CreateCustomer)),
            });
    }

    public override async Task ReadStateAsync(IServiceProvider services, CompanyState state)
    {
        foreach (var role in services.GetRequiredService<RoleManager<IRole>>().Roles.ToList().OfType<Role>())
        {
            state.Add("roles", role.RoleName, new
            {
                Permissions = role.RoleClaims.Where(claim => claim.ClaimType == "Permission").Select(claim => claim.ClaimValue).Order(StringComparer.Ordinal),
            }, "RolesDocument");
        }

        foreach (var user in await services.ReadDocumentsAsync<User>())
        {
            // The administrator of the set-up gets another id on every site.
            state.Add("users", user.UserName, new { user.Email, user.IsEnabled, Roles = user.RoleNames.Order(StringComparer.Ordinal) }, user.UserId);
        }

        foreach (var team in await services.GetRequiredService<ITeamManager>().GetAllAsync())
        {
            state.Add("teams", team.ItemId, new { team.Name, Kind = team.Kind.ToString(), team.ParentId, team.Enabled });
        }

        foreach (var staff in await services.GetRequiredService<IStaffMemberManager>().GetAllAsync())
        {
            state.Add("staff", staff.ItemId, new
            {
                staff.DisplayName,
                staff.Email,
                staff.Phone,
                staff.EmployeeNumber,
                staff.JobTitle,
                staff.UserId,
                staff.ManagerId,
                staff.HireDate,
                staff.TerminationDate,
                Status = staff.Status.ToString(),
                EmploymentType = staff.EmploymentType.ToString(),
                staff.TimeZoneId,
                staff.ContractedHoursPerWeek,
                Teams = staff.TeamMemberships.OrderBy(membership => membership.TeamId, StringComparer.Ordinal).Select(membership => new { membership.TeamId, membership.EffectiveFrom, membership.EffectiveTo, Role = membership.Role.ToString() }),
            });
        }

        foreach (var account in await services.ReadContentAsync(AccountsConstants.ContentTypes.Account))
        {
            var business = account.GetOrCreate<B2BAccountPart>();

            state.Add("accounts", account.ContentItemId, new
            {
                Name = account.DisplayText,
                business.Enabled,
                business.BillingEmail,
                Terms = business.Terms,
                Owner = account.GetOrCreate<AccountTeamPart>().OwnerStaffId,
                Team = account.GetOrCreate<AccountTeamPart>().TeamStaffIds,
                Members = account.GetOrCreate<AccountMembersPart>().Members.Select(member => member.UserId),
                Locations = account.GetOrCreate<AccountLocationsPart>().Locations.Select(location => new { location.LocationId, location.Name, location.IsBilling, location.Address }),
            });
        }

        foreach (var contact in await services.ReadContentAsync(ContactType))
        {
            state.Add("contacts", contact.ContentItemId, new
            {
                Name = contact.DisplayText,
                Account = contact.Json("ContainedPart", "ListContentItemId"),
                Details = contact.Json(ContactType),
                Consent = contact.Json("OmnichannelContactPart"),
                Methods = (contact.Json(OmnichannelConstants.NamedParts.ContactMethods, "ContentItems") as JsonArray)?
                    .Select(method => method["EmailInfoPart"]?["Email"]?["Text"] ?? method["PhoneNumberInfoPart"]?["Number"]?["PhoneNumber"]),
            });
        }

        foreach (var customer in await services.ReadDocumentsAsync<Customer>(CustomersConstants.CollectionName))
        {
            state.Add("customers", customer.ItemId, new
            {
                Kind = customer.Kind.ToString(),
                Status = customer.Status.ToString(),
                Name = customer.GetName(),
                customer.Email,
                customer.Phone,
                customer.AcceptsMarketing,
                customer.IsTaxExempt,
                customer.DefaultBillingAddressId,
                customer.DefaultShippingAddressId,
                Addresses = customer.Addresses.Select(address => address.Address),
            });
        }
    }

    private const string ContactType = "Contact";

    private static async Task CreateLoginsAsync(IServiceProvider services, ReferenceTables tables)
    {
        var users = services.GetRequiredService<IUserService>();

        foreach (var row in tables["staff"].Where(row => row["userName"] is not null))
        {
            var errors = new List<string>();
            var user = await users.CreateUserAsync(new User
            {
                UserId = ReferenceId.For("user", row["userName"]),
                UserName = row["userName"],
                Email = row["email"],
                EmailConfirmed = true,
                IsEnabled = true,
                RoleNames = [row["role"]],
            }, TestSiteLogin.Password, (_, message) => errors.Add(message));

            if (user is null)
            {
                throw new InvalidOperationException($"The login '{row["userName"]}' could not be created: {string.Join(" ", errors)}");
            }
        }
    }

    private static JsonObject CreateStaff(ReferenceTables tables, ReferenceRow row, int index)
        => new()
        {
            ["itemId"] = ReferenceId.For("staff", row.Key),
            ["displayName"] = $"{row["firstName"]} {row["lastName"]}",
            ["userName"] = row["userName"],
            ["email"] = row["email"],
            ["phone"] = row["phone"],
            ["employeeNumber"] = $"H{101 + index}",
            ["jobTitle"] = row["jobTitle"],
            ["employmentType"] = row["employmentType"],
            ["status"] = row["status"],
            ["hireDate"] = row["hireDate"],
            ["terminationDate"] = row["terminationDate"],
            ["timeZoneId"] = ReferenceCompanyOptions.TimeZone,
            ["managerId"] = row["manager"] is { } manager ? ReferenceId.For("staff", manager) : null,
            ["contractedHoursPerWeek"] = row["employmentType"] == "PartTime" ? 24 : 40,
            ["teams"] = new JsonArray(new JsonObject
            {
                ["teamId"] = ReferenceId.For("team", row["team"]),
                ["effectiveFrom"] = row["hireDate"],
                ["isPrimary"] = true,
                ["role"] = tables["staff"].Any(person => person["manager"] == row.Key) ? "Manager" : "Member",
            }),
        };

    private static JsonObject CreateAccount(ReferenceRow row)
        => CreateContent("account", row.Key, AccountsConstants.ContentTypes.Account, row["name"], new JsonObject
        {
            ["AccountPart"] = new JsonObject(),
            ["AccountTeamPart"] = new JsonObject { ["OwnerStaffId"] = ReferenceId.For("staff", row["owner"]), ["TeamStaffIds"] = new JsonArray() },
            ["AccountLocationsPart"] = new JsonObject
            {
                ["Locations"] = new JsonArray(new JsonObject
                {
                    ["LocationId"] = ReferenceId.For("location", row.Key),
                    ["Name"] = "Main office",
                    ["IsBilling"] = true,
                    ["Address"] = CreateAddress(row, company: row["name"]),
                }),
            },
            ["B2BAccountPart"] = new JsonObject { ["Enabled"] = true, ["BillingEmail"] = row["billingEmail"] },
        });

    private static JsonObject CreateContact(ReferenceRow row)
        => CreateContent("contact", row.Key, ContactType, $"{row["firstName"]} {row["lastName"]}", new JsonObject
        {
            ["ContainedPart"] = new JsonObject
            {
                ["ListContentItemId"] = ReferenceId.For("account", row["account"]),
                ["ListContentType"] = AccountsConstants.ContentTypes.Account,
                ["Order"] = 0,
            },
            [ContactType] = CreatePerson(row),
            ["OmnichannelContactPart"] = new JsonObject { ["TimeZoneId"] = ReferenceCompanyOptions.TimeZone },
            [OmnichannelConstants.NamedParts.ContactMethods] = CreateContactMethods("contact", row, row["phone"]),
        });

    /// <summary>
    /// Writes the name and job title fields of a contact or a lead.
    /// </summary>
    internal static JsonObject CreatePerson(ReferenceRow row)
        => new()
        {
            ["FirstName"] = new JsonObject { ["Text"] = row["firstName"] },
            ["LastName"] = new JsonObject { ["Text"] = row["lastName"] },
            ["JobTitle"] = new JsonObject { ["Text"] = row["jobTitle"] },
        };

    /// <summary>
    /// Writes the email address and the phone number of a contact or a lead.
    /// </summary>
    internal static JsonObject CreateContactMethods(string kind, ReferenceRow row, string phone)
    {
        var methods = new JsonArray();

        if (row["email"] is { } email)
        {
            methods.Add(CreateContent(kind + "-email", row.Key, OmnichannelConstants.ContentTypes.EmailAddress, email, new JsonObject
            {
                ["EmailInfoPart"] = new JsonObject { ["Email"] = new JsonObject { ["Text"] = email } },
            }));
        }

        if (phone is not null)
        {
            methods.Add(CreateContent(kind + "-phone", row.Key, OmnichannelConstants.ContentTypes.PhoneNumber, phone, new JsonObject
            {
                ["PhoneNumberInfoPart"] = new JsonObject
                {
                    ["Number"] = new JsonObject { ["PhoneNumber"] = phone },
                    ["Type"] = new JsonObject { ["Text"] = "Office" },
                },
            }));
        }

        return new JsonObject { ["ContentItems"] = methods };
    }

    /// <summary>
    /// Writes a published content item with an id that is the same on every site.
    /// </summary>
    internal static JsonObject CreateContent(string kind, string key, string contentType, string title, JsonObject parts)
    {
        var contentItem = new JsonObject
        {
            ["ContentItemId"] = ReferenceId.For(kind, key),
            ["ContentItemVersionId"] = ReferenceId.For(kind + "-version", key),
            ["ContentType"] = contentType,
            ["DisplayText"] = title,
            ["Latest"] = true,
            ["Published"] = true,
            ["TitlePart"] = new JsonObject { ["Title"] = title },
        };

        foreach (var (name, part) in parts)
        {
            contentItem[name] = part?.DeepClone();
        }

        return contentItem;
    }

    /// <summary>
    /// Writes the address of a row.
    /// </summary>
    internal static JsonObject CreateAddress(ReferenceRow row, string name = null, string company = null)
        => new()
        {
            ["Name"] = name,
            ["Company"] = company,
            ["AddressLine1"] = row["addressLine1"],
            ["City"] = row["city"],
            ["Region"] = row["region"],
            ["PostalCode"] = row["postalCode"],
            ["Country"] = row["country"],
        };

    /// <summary>
    /// Reads the address of a row, for a record that is not written as JSON.
    /// </summary>
    internal static Address ReadAddress(ReferenceRow row, string name, string company)
        => new()
        {
            Name = name,
            Company = company,
            AddressLine1 = row["addressLine1"],
            City = row["city"],
            Region = row["region"],
            PostalCode = row["postalCode"],
            Country = row["country"],
        };

    private static JsonObject CreateCustomer(ReferenceRow row)
    {
        var addressId = ReferenceId.For("customer-address", row.Key);

        return new JsonObject
        {
            ["ItemId"] = ReferenceId.For("customer", row.Key),
            ["Kind"] = row["kind"],
            ["FirstName"] = row["firstName"],
            ["LastName"] = row["lastName"],
            ["CompanyName"] = row["companyName"],
            ["Email"] = row["email"],
            ["Phone"] = row["phone"],
            ["AcceptsMarketing"] = row.Flag("acceptsMarketing"),
            ["Addresses"] = new JsonArray(new JsonObject
            {
                ["AddressId"] = addressId,
                ["Label"] = row["kind"] == "Business" ? "Office" : "Home",
                ["Address"] = CreateAddress(row, row["firstName"] is null ? null : $"{row["firstName"]} {row["lastName"]}", row["companyName"]),
            }),
            ["DefaultBillingAddressId"] = addressId,
            ["DefaultShippingAddressId"] = addressId,
        };
    }
}
