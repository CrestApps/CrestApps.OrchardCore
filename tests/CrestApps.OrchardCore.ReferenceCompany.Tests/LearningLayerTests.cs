using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

public sealed class LearningLayerTests : IClassFixture<LearningLayerSite>
{
    private readonly LearningLayerSite _site;
    private readonly LearningAnswers _answers;

    public LearningLayerTests(LearningLayerSite site)
    {
        _site = site;
        _answers = new ReferenceAnswers(site.Tables).Learning;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.Learning);

    [Fact]
    public async Task RequiredTraining_StandsAsTheAnswersSay()
    {
        var people = _site.Tables["staff"].Where(row => row["userName"] is not null).ToDictionary(row => ReferenceId.For("user", row["userName"]), row => row.Key, StringComparer.Ordinal);
        var requirements = _site.Tables["learning-requirements"].ToDictionary(row => ReferenceId.For("learning-requirement", row.Key), row => row.Key, StringComparer.Ordinal);
        var assignments = await _site.InTenantAsync(services => services.GetRequiredService<IRequiredLearningService>().ListForUsersAsync(people.Keys, TestContext.Current.CancellationToken));

        Assert.Equal(
            _answers.Training.Select(training => $"{training.Person} {training.Requirement} {training.State} {ReferenceSeedContext.ToUtc(training.DueOn.ToDateTime(new TimeOnly(23, 59, 59))):s}").Order(StringComparer.Ordinal),
            assignments.Select(assignment => $"{people[assignment.UserId]} {requirements[assignment.RequirementId]} {assignment.State} {assignment.DueUtc:s}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Certificates_StandAsTheAnswersSay()
    {
        var page = await _site.InTenantAsync(services => services.GetRequiredService<ICertificationRecordService>().PageAsync(new CertificationRecordQuery(), 0, 100, TestContext.Current.CancellationToken));

        Assert.Equal(
            _answers.Certificates.Values.Select(certificate => (ReferenceId.For("certificate", certificate.Key), certificate.State, certificate.ExpiresOn, certificate.IsRenewed)).Order(),
            page.Items.Select(record => (record.ItemId, record.Status.ToString(), record.ExpiresOn.Value, record.RenewedByRecordId is not null)).Order());
    }

    [Fact]
    public async Task CertificatesThatEndSoon_AreTheOnesOfTheAnswers()
    {
        var page = await _site.InTenantAsync(services => services.GetRequiredService<ICertificationRecordService>().PageAsync(
            new CertificationRecordQuery { Status = CertificationStatus.Valid, ExpiresOnOrBefore = new DateOnly(2027, 1, 31) },
            0,
            100,
            TestContext.Current.CancellationToken));

        Assert.Equal(_answers.ExpiringWithin(55).Select(certificate => ReferenceId.For("certificate", certificate.Key)), page.Items.OrderBy(record => record.ExpiresOn).Select(record => record.ItemId));
    }
}
