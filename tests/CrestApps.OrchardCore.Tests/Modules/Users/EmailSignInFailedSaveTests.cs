using CrestApps.OrchardCore.Users.Controllers;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// #1800: the right code was used up before what it proves was saved. When the save failed, the page said the code was wrong,
/// and the same code no longer worked. And confirming an address signed the browser in again without the 'Remember me' the
/// session had. These run both controllers over Orchard Core's user store on SQLite, with a user event handler that refuses
/// the first update that follows a right code.
/// </summary>
public sealed class EmailSignInFailedSaveTests : IAsyncLifetime
{
    private const string Email = "pat@example.test";
    private const string TryAgain = "That didn't work. Try the same code again, or ask for a new one.";
    private const string AskAgain = "That didn't work. Ask for a new code and try again.";

    private readonly UpdateHook _refusal = new();

    private EmailSignInHarness _harness;

    public async ValueTask InitializeAsync()
    {
        _harness = await EmailSignInHarness.CreateAsync();
        _harness.UserEventHandlers.Add(_refusal);
    }

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    /// <summary>
    /// The account without credentials is proved by the code; the one with a password gets a new security stamp instead.
    /// </summary>
    /// <param name="withPassword">Whether the account has a password nobody proved is the owner's.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenWhatTheCodeProvesCantBeSaved_ThePageSaysSo_AndTheSameCodeStillSignsIn(bool withPassword)
    {
        // Arrange
        await CreateUserAsync(withPassword);
        await _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));
        var code = Assert.Single(_harness.Sender.Sent).Code;
        _refusal.Armed = true;

        // Act
        var (refused, errors) = await PostAsync(services => _harness.CreateController(services), controller => controller.Code(new EmailSignInViewModel { Email = Email, Code = code }));
        var again = await _harness.InRequestAsync(services => _harness.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = code }));

        // Assert: the code page again, with what happened, and no sign-in until the save works.
        Assert.IsType<ViewResult>(refused);
        Assert.Equal([TryAgain], errors);
        Assert.IsType<LocalRedirectResult>(again);
        Assert.Single(_harness.SignIns);
    }

    [Fact]
    public async Task WhenTheConfirmationCantBeSaved_ThePageSaysSo_AndTheSameCodeStillConfirms()
    {
        // Arrange
        await CreateUserAsync(withPassword: true);
        var code = await AskToConfirmAsync();
        _refusal.Armed = true;

        // Act
        var (refused, errors) = await PostAsync(services => _harness.CreateConfirmController(services, "user-1"), controller => controller.ConfirmCode(new EmailSignInViewModel { Code = code }));
        var again = await _harness.InRequestAsync(services => _harness.CreateConfirmController(services, "user-1").ConfirmCode(new EmailSignInViewModel { Code = code }));

        // Assert
        Assert.IsType<ViewResult>(refused);
        Assert.Equal([TryAgain], errors);
        Assert.IsType<LocalRedirectResult>(again);
    }

    [Fact]
    public async Task ACodeThatWorked_IsStillUsedUp()
    {
        // Arrange
        await CreateUserAsync(withPassword: false);
        await _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));
        var code = Assert.Single(_harness.Sender.Sent).Code;

        // Act
        var first = await _harness.InRequestAsync(services => _harness.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = code }));
        var second = await _harness.InRequestAsync(services => _harness.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = code }));

        // Assert
        Assert.IsType<LocalRedirectResult>(first);
        Assert.IsType<ViewResult>(second);
        Assert.Single(_harness.SignIns);
    }

    /// <summary>
    /// A newer code that was asked for and used while the save of the first one failed stays used up.
    /// </summary>
    [Fact]
    public async Task ACodeGivenBack_IsOnlyTheOneThatWasTyped()
    {
        // Arrange
        await CreateUserAsync(withPassword: false);
        var codes = _harness.CreateCodes();
        var first = await codes.IssueAsync("user-1", Email, TestContext.Current.CancellationToken);
        Assert.True(await codes.VerifyAsync("user-1", Email, first, TestContext.Current.CancellationToken));
        var second = await codes.IssueAsync("user-1", Email, TestContext.Current.CancellationToken);
        Assert.True(await codes.VerifyAsync("user-1", Email, second, TestContext.Current.CancellationToken));

        // Act
        await codes.GiveBackAsync("user-1", Email, first, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(await codes.VerifyAsync("user-1", Email, second, TestContext.Current.CancellationToken));
        Assert.False(await codes.VerifyAsync("user-1", Email, first, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A second request with the right code comes in while the first is saving what the code proves.
    /// </summary>
    /// <param name="isSaved">Whether the first request's save works.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACodeWhoseProofIsBeingSaved_SignsNoSecondRequestIn(bool isSaved)
    {
        // Arrange
        await CreateUserAsync(withPassword: false);
        await _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));
        var code = Assert.Single(_harness.Sender.Sent).Code;
        IActionResult second = null;
        _refusal.Armed = !isSaved;
        _refusal.BeforeNextUpdate = async () => second = await PostCodeAsync(code);

        // Act
        var first = await PostCodeAsync(code);

        // Assert: the code works again only once the first request couldn't save.
        Assert.IsType<ViewResult>(second);
        Assert.Equal(isSaved, first is LocalRedirectResult);
        Assert.Equal(isSaved ? 1 : 0, _harness.SignIns.Count);
        Assert.Equal(!isSaved, await PostCodeAsync(code) is LocalRedirectResult);
        Assert.Single(_harness.SignIns);
    }

    [Fact]
    public async Task TheSameRightCode_PostedManyTimesAtOnce_IsRightOnce()
    {
        // Arrange
        await CreateUserAsync(withPassword: false);
        var code = await _harness.CreateCodes().IssueAsync("user-1", Email, TestContext.Current.CancellationToken);

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(
            () => _harness.CreateCodes().VerifyAsync("user-1", Email, code, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken)));

        // Assert
        Assert.Single(results, isRight => isRight);
    }

    [Fact]
    public async Task ASaveThatFailed_CountsAsOneOfTheFiveTriesOfTheCode()
    {
        // Arrange
        await CreateUserAsync(withPassword: false);
        await _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));
        var code = Assert.Single(_harness.Sender.Sent).Code;

        var messages = new List<string>();

        // Act
        for (var attempt = 0; attempt < 5; attempt++)
        {
            _refusal.Armed = true;
            messages.AddRange((await PostAsync(services => _harness.CreateController(services), controller => controller.Code(new EmailSignInViewModel { Email = Email, Code = code }))).Errors);
            Assert.False(_refusal.Armed);
        }

        var sixth = await PostCodeAsync(code);

        // Assert: after the last try the page asks for a new code, since the same one no longer works.
        Assert.Equal([TryAgain, TryAgain, TryAgain, TryAgain, AskAgain], messages);
        Assert.IsType<ViewResult>(sixth);
        Assert.Empty(_harness.SignIns);
    }

    /// <summary>
    /// The code is used up once it opens the page that asks whether to use the email instead of the account's sign-ins, so the
    /// answer can be given again when it couldn't be saved.
    /// </summary>
    [Fact]
    public async Task WhenUsingTheEmailInsteadCantBeSaved_TheSameChoiceIsShownAgain_AndWorks()
    {
        // Arrange: an account that signs in only through GitHub.
        await _harness.CreateUserAsync(new User { UserId = "user-1", UserName = "pat", Email = Email, EmailConfirmed = true, IsEnabled = true }, withPassword: false);
        await _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));
        var choice = Choice(await PostCodeAsync(Assert.Single(_harness.Sender.Sent).Code));
        _refusal.Armed = true;

        // Act
        var (refused, errors) = await PostAsync(services => _harness.CreateController(services), controller => controller.TakeBack(new EmailSignInViewModel { Token = choice.Token }));
        var again = Choice(refused);
        var signedInTooEarly = _harness.SignIns.Count;
        var result = await _harness.InRequestAsync(services => _harness.CreateController(services).TakeBack(new EmailSignInViewModel { Token = again.Token }));

        // Assert: the login is still named, because nothing was removed the first time.
        Assert.Equal(["That didn't work. Try again."], errors);
        Assert.Equal("GitHub", again.LoginProviders);
        Assert.Equal(0, signedInTooEarly);
        Assert.IsType<LocalRedirectResult>(result);
        Assert.Single(_harness.SignIns);

        static EmailSignInViewModel Choice(IActionResult result)
        {
            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("TakeBack", view.ViewName);

            return Assert.IsType<EmailSignInViewModel>(view.Model);
        }
    }

    /// <summary>
    /// A first proof ends every session, this browser's too, which is signed in again as it was.
    /// </summary>
    /// <param name="remembered">Whether the user signed in with 'Remember me'.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmingAnAddress_KeepsWhetherTheSessionIsRemembered(bool remembered)
    {
        // Arrange
        await CreateUserAsync(withPassword: true);
        _harness.SessionIsPersistent = remembered;
        var code = await AskToConfirmAsync();

        // Act
        await _harness.InRequestAsync(services => _harness.CreateConfirmController(services, "user-1").ConfirmCode(new EmailSignInViewModel { Code = code }));

        // Assert
        Assert.Equal(remembered, Assert.Single(_harness.SignIns).IsPersistent);
    }

    private Task<string> CreateUserAsync(bool withPassword)
        => _harness.CreateUserAsync(new User { UserId = "user-1", UserName = "pat", Email = Email, EmailConfirmed = withPassword, IsEnabled = true }, withPassword, withLogin: false);

    private async Task<string> AskToConfirmAsync()
    {
        await _harness.InRequestAsync(services => _harness.CreateConfirmController(services, "user-1").Confirm(new EmailSignInViewModel()));

        return Assert.Single(_harness.Sender.Sent).Code;
    }

    private Task<IActionResult> PostCodeAsync(string code)
        => _harness.InRequestAsync(services => _harness.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = code }));

    private Task<(IActionResult Result, string[] Errors)> PostAsync<T>(Func<IServiceProvider, T> create, Func<T, Task<IActionResult>> post)
        where T : Controller
        => _harness.InRequestAsync(async services =>
        {
            var controller = create(services);
            var result = await post(controller);

            return (result, (string[])[.. controller.ModelState.Values.SelectMany(value => value.Errors).Select(error => error.ErrorMessage)]);
        });

    // Does what a test asks before the next update, and refuses the first update after it is armed, as any user event handler, or a save that lost a race, may.
    private sealed class UpdateHook : UserEventHandlerBase
    {
        public bool Armed { get; set; }

        public Func<Task> BeforeNextUpdate { get; set; }

        public override async Task UpdatingAsync(UserUpdateContext context)
        {
            if (BeforeNextUpdate is { } before)
            {
                BeforeNextUpdate = null;
                await before();
            }

            if (Armed)
            {
                Armed = false;
                context.Cancel = true;
            }
        }
    }
}
