using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.KnowledgeBase;

/// <summary>
/// What an approval of an article is about: all its content, whatever a site added to the type, and nothing the site
/// keeps on the article itself.
/// </summary>
public sealed class KnowledgeArticleFingerprintTests
{
    [Fact]
    public void Compute_AnArticleReadBack_IsTheSame()
    {
        // Arrange: values set in memory, with a date, a number and a text the encoder escapes.
        var article = Article();
        ((JsonObject)article.Content)["SitePart"] = new JsonObject
        {
            ["When"] = new DateTime(2026, 12, 27, 8, 30, 0, DateTimeKind.Utc),
            ["Price"] = 12.50m,
            ["Text"] = "Ünïcode <b>&</b> 'quotes' + emoji 🙂",
        };

        // Act
        var readBack = JConvert.DeserializeObject<ContentItem>(JConvert.SerializeObject(article));

        // Assert
        Assert.Equal(KnowledgeArticleFingerprint.Compute(article), KnowledgeArticleFingerprint.Compute(readBack));
    }

    [Fact]
    public void Compute_PropertiesInAnotherOrderOrEmpty_IsTheSame()
    {
        // Arrange
        var first = Article();
        var second = Article();
        ((JsonObject)first.Content)["SitePart"] = new JsonObject { ["A"] = "1", ["B"] = "2" };
        ((JsonObject)second.Content)["SitePart"] = new JsonObject { ["B"] = "2", ["C"] = null, ["A"] = "1" };

        // Act and assert
        Assert.Equal(KnowledgeArticleFingerprint.Compute(first), KnowledgeArticleFingerprint.Compute(second));
    }

    [Fact]
    public void Compute_WhatTheSiteKeepsItself_DoesNotCount()
    {
        // Arrange
        var article = Article();
        var asked = KnowledgeArticleFingerprint.Compute(article);

        // Act
        article.Alter<KnowledgeArticleLifecyclePart>(part =>
        {
            part.State = KnowledgeArticleState.InReview;
            part.ReviewReminderSentFor = new DateOnly(2026, 12, 1);
        });
        article.Alter<KnowledgeArticlePart>(part =>
        {
            part.HelpfulCount = 3;
            part.NotHelpfulCount = 1;
        });
        article.ContentItemVersionId = "another-version";
        article.ModifiedUtc = new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc);

        // Assert
        Assert.Equal(asked, KnowledgeArticleFingerprint.Compute(article));
    }

    [Theory]
    [InlineData("title")]
    [InlineData("summary")]
    [InlineData("site field")]
    [InlineData("order of a list")]
    [InlineData("who can read it")]
    public void Compute_AnyOtherChange_Counts(string change)
    {
        // Arrange
        var article = Article();
        var content = (JsonObject)article.Content;
        var asked = KnowledgeArticleFingerprint.Compute(article);

        // Act
        switch (change)
        {
            case "title":
                article.DisplayText = "Another title";
                break;
            case "summary":
                article.Alter<KnowledgeArticlePart>(part => part.Summary = "Another summary.");
                break;
            case "site field":
                content[KnowledgeBaseConstants.ArticleType]["Steps"]["Text"] = "Another step.";
                break;
            case "order of a list":
                content[KnowledgeBaseConstants.ArticleType]["Steps"]["Tags"] = new JsonArray("b", "a");
                break;
            case "who can read it":
                content[KnowledgeBaseConstants.WhoCanReadItPart] = new JsonObject { ["RoleNames"] = new JsonArray() };
                break;
        }

        // Assert
        Assert.NotEqual(asked, KnowledgeArticleFingerprint.Compute(article));
    }

    private static ContentItem Article()
    {
        var article = new ContentItem
        {
            ContentItemId = "article-1",
            ContentItemVersionId = "version-1",
            ContentType = KnowledgeBaseConstants.ArticleType,
            DisplayText = "Reset a password",
        };
        article.Apply(new KnowledgeArticlePart { Summary = "How to reset a password." });
        article.Apply(new KnowledgeArticleLifecyclePart { OwnerId = "owner" });
        ((JsonObject)article.Content)[KnowledgeBaseConstants.WhoCanReadItPart] = new JsonObject { ["RoleNames"] = new JsonArray("Editor") };
        ((JsonObject)article.Content)[KnowledgeBaseConstants.ArticleType] = new JsonObject
        {
            ["Steps"] = new JsonObject { ["Text"] = "Open the settings.", ["Tags"] = new JsonArray("a", "b") },
        };

        return article;
    }
}
