using CrestApps.OrchardCore.AI.Agent.Communications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Users;
using System.Security.Claims;

namespace CrestApps.OrchardCore.Tests.Agent.Communications;

public sealed class SendEmailToolTests
{
    [Fact]
    public async Task InvokeAsync_ForASignedInCaller_ShouldSendEmailWithoutSender()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        emailService
            .Setup(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() });

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["to"] = "test@example.com",
            ["subject"] = "Test Subject",
            ["body"] = "<p>Test body</p>",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(
            x => x.SendAsync(
                It.Is<MailMessage>(m =>
                    m.To == "test@example.com"
                    && m.Subject == "Test Subject"
                    && m.HtmlBody == "<p>Test body</p>"
                    && m.Sender == null
                    && m.From == null
                    && m.ReplyTo == null),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task InvokeAsync_WithHttpContext_ShouldSendEmailWithoutSenderOrReplyTo()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        emailService
            .Setup(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var mockUser = new Mock<IUser>();
        var userManager = MockUserManager();
        userManager
            .Setup(x => x.GetUserAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>()))
            .ReturnsAsync(mockUser.Object);
        userManager
            .Setup(x => x.GetEmailAsync(mockUser.Object))
            .ReturnsAsync("sender@example.com");

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-id")], "TestAuthentication")),
        };
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(httpContext);

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object, userManager.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["to"] = "recipient@example.com",
            ["subject"] = "Hello",
            ["body"] = "World",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(
            x => x.SendAsync(
                It.Is<MailMessage>(m =>
                    m.Sender == null
                    && m.From == null
                    && m.ReplyTo == null),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        userManager.Verify(x => x.GetUserAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WithMissingTo_ShouldReturnErrorMessage()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() });

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["subject"] = "Test",
            ["body"] = "Test",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WithMissingSubject_ShouldReturnErrorMessage()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() });

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["to"] = "test@example.com",
            ["body"] = "Test",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WithMissingBody_ShouldReturnErrorMessage()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() });

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["to"] = "test@example.com",
            ["subject"] = "Test",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_WithCcAndBcc_ShouldSetOptionalFields()
    {
        // Arrange
        var emailService = new Mock<IEmailService>();
        emailService
            .Setup(x => x.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var httpContextAccessor = new Mock<IHttpContextAccessor>();
        httpContextAccessor.Setup(x => x.HttpContext).Returns(new DefaultHttpContext { User = AuthorizedCallerServiceCollectionExtensions.SignedInUser() });

        var services = CreateServiceProvider(emailService.Object, httpContextAccessor.Object);

        var tool = new SendEmailTool();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["to"] = "test@example.com",
            ["subject"] = "Test",
            ["body"] = "Body",
            ["cc"] = "cc@example.com",
            ["bcc"] = "bcc@example.com",
        })
        {
            Services = services,
        };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        emailService.Verify(
            x => x.SendAsync(
                It.Is<MailMessage>(m =>
                    m.Cc == "cc@example.com"
                    && m.Bcc == "bcc@example.com"),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static ServiceProvider CreateServiceProvider(
        IEmailService emailService,
        IHttpContextAccessor httpContextAccessor,
        UserManager<IUser> userManager = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(emailService);
        services.AddSingleton(httpContextAccessor);
        services.AddAllowingAuthorization();
        services.AddSingleton<ILogger<SendEmailTool>>(NullLogger<SendEmailTool>.Instance);

        // The caller holds the permission to send e-mail to any address.
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());
        services.AddSingleton(authorization.Object);

        if (userManager is not null)
        {
            services.AddSingleton(userManager);
        }
        else
        {
            services.AddSingleton(MockUserManager().Object);
        }

        return services.BuildServiceProvider();
    }

    private static Mock<UserManager<IUser>> MockUserManager()
    {
        var store = new Mock<IUserStore<IUser>>();

        return new Mock<UserManager<IUser>>(
            store.Object,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null);
    }
}
