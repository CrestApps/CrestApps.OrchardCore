using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Deployments;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Recipes;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PhoneNumbers.Core.Services;
using Moq;
using OrchardCore.Deployment;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Consent;

/// <summary>
/// Consents move to another site with their wording and their withdrawal, and an erasure takes the person out of them.
/// </summary>
public sealed class ConsentGrantPortabilityTests
{
    [Fact]
    public async Task AnExport_ImportedOnAnotherSite_GivesTheSameConsents()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var source = await ConsentGrantSite.CreateAsync(cancellationToken);
        await using var target = await ConsentGrantSite.CreateAsync(cancellationToken);
        await source.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written()));
        var withdrawn = await source.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written(request => request.Seller = "Contoso")));
        await source.UseAsync(grants => grants.RevokeAsync(withdrawn.Grant.ItemId, "asked"));
        var result = new DeploymentPlanResult(new Mock<IFileBuilder>().Object, new RecipeDescriptor());

        // Act
        await source.UseAsync(async grants =>
        {
            await new ConsentGrantsDeploymentSource(grants).ProcessDeploymentStepAsync(new ConsentGrantsDeploymentStep(), result);

            return true;
        });
        var context = new RecipeExecutionContext { Name = ConsentGrantsStep.StepKey, Step = Assert.Single(result.Steps).DeepClone().AsObject() };
        await target.UseAsync(async grants =>
        {
            await new ConsentGrantsStep(grants).ExecuteAsync(context);

            return true;
        });

        // Assert
        var imported = await target.UseAsync(grants => grants.FindAsync("+13055550101", cancellationToken));

        Assert.Empty(context.Errors);
        Assert.Equal(2, imported.Count);
        Assert.Single(imported, grant => grant.RevokedUtc is not null && grant.Seller == "Contoso");
        Assert.All(imported, grant => Assert.True(ConsentWording.IsIntact(grant)));
        Assert.DoesNotContain("203.0.113.7", result.Steps[0].ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnErasure_WithdrawsTheConsent_AndKeepsOnlyTheProof()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var site = await ConsentGrantSite.CreateAsync(cancellationToken);
        var id = (await site.UseAsync(grants => grants.RecordAsync(DefaultConsentGrantServiceTests.Written()))).Grant.ItemId;
        var hasher = new Mock<IKeyedHasher>();
        hasher.Setup(item => item.Hash(It.IsAny<string>(), It.IsAny<string>())).Returns("hash");

        // Act
        await using (var session = site.Store.CreateSession())
        {
            var contributor = new ConsentGrantPersonalDataContributor(site.CreateService(session), session, hasher.Object, new DefaultPhoneNumberService(), site.Clock);
            var subject = new PersonalDataSubject(phoneNumber: "+1 (305) 555-0101");
            await contributor.AnonymizeAsync(new PersonalDataAnonymizeContext(subject, "erased", new PersonalDataAnonymizeResult()), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Assert
        var grant = await site.UseAsync(grants => grants.GetAsync(id));

        Assert.Equal("hash", grant.Address);
        Assert.Null(grant.Evidence.SignUpAddress);
        Assert.NotNull(grant.RevokedUtc);
        Assert.Equal("You may call me with an AI voice.", grant.Evidence.Text);
        Assert.Empty(await site.UseAsync(grants => grants.FindAsync("+13055550101")));
    }
}
