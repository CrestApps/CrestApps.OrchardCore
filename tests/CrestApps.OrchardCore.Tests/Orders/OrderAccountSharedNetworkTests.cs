using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.Users.Models;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The limit on accounts made from an order (#1798). Behind a proxy whose forwarded address no one applied, every visitor
/// has the proxy's address: counted by it, five accounts an hour were all the store made, and a guest with the link from
/// their e-mail couldn't choose a password.
/// </summary>
public sealed class OrderAccountSharedNetworkTests
{
    private readonly IAttemptLimiter _limiter = CreateLimiter(new CrestApps.OrchardCore.Orders.Startup());

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task OneGuestsAttempts_DontStopAnotherGuestsAccount_BehindAProxyNoOneApplied(string proxy)
    {
        // Arrange
        var guest = new OrderAccountHarness(limiter: _limiter, orderId: "order-a");
        var other = new OrderAccountHarness(limiter: _limiter, orderId: "order-b", customerEmail: "ben@example.test");

        // Act
        for (var i = 0; i < 6; i++)
        {
            await CreateAsync(guest, proxy);
        }

        await CreateAsync(other, proxy);

        // Assert: the guest is still held to five.
        Assert.Equal(5, guest.EmailsSent);
        Assert.Equal(1, other.EmailsSent);
    }

    /// <summary>
    /// The link goes to the address on the order, which anyone can type. It gets five an hour, however many orders name it.
    /// </summary>
    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task TheAddressOnSeveralOrders_IsSentFiveLinks(string proxy)
    {
        // Arrange
        var orders = new[] { "pat@example.test", " PAT@example.test", "Pat@Example.Test " }
            .Select((email, i) => new OrderAccountHarness(limiter: _limiter, orderId: "order-" + i, customerEmail: email))
            .ToArray();

        // Act
        foreach (var order in orders)
        {
            for (var i = 0; i < 5; i++)
            {
                await CreateAsync(order, proxy);
            }
        }

        // Assert
        Assert.Equal(5, orders.Sum(order => order.EmailsSent));
    }

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task OneGuestsAttempts_DontStopAnotherGuestFromFinishingTheirAccount_BehindAProxyNoOneApplied(string proxy)
    {
        // Act
        var own = await SendPasswordsAsync(6, proxy, _ => "ana");
        var other = await SendPasswordsAsync(1, proxy, _ => "ben");

        // Assert
        Assert.Equal([false, false, false, false, false, true], own);
        Assert.Equal([false], other);
    }

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task TheGuestsBehindSuchAProxy_AreRefused_OnceTogetherTheyTriedAHundredAndTwentyTimes(string proxy)
    {
        // Act
        var answers = await SendPasswordsAsync(121, proxy, i => "account-" + i);
        var order = new OrderAccountHarness(limiter: _limiter);
        await CreateAsync(order, proxy);
        var otherAddress = await SendPasswordsAsync(1, OtherPrivateAddress, _ => "ben");

        // Assert: making an account counts with them, and somebody at another private address has a limit of their own.
        Assert.All(answers.Take(120), Assert.False);
        Assert.True(answers[^1]);
        Assert.Equal(0, order.EmailsSent);
        Assert.Equal([false], otherAddress);
    }

    /// <summary>
    /// A request can name any account, or none. Those that name none that waits for its link share one limit, the size of one
    /// guest's, so they don't use up what everybody shares.
    /// </summary>
    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task RequestsForAccountsThatArentThere_DontStopTheOthersBehindSuchAProxy(string proxy)
    {
        // Act
        var madeUp = await SendPasswordsAsync(130, proxy, i => i % 10 == 0 ? null : "made-up-" + i);
        var other = await SendPasswordsAsync(1, proxy, _ => "ben");

        // Assert
        Assert.All(madeUp.Take(5), Assert.False);
        Assert.All(madeUp.Skip(5), Assert.True);
        Assert.Equal([false], other);
    }

    [Fact]
    public async Task AVisitorWithAnAddressOfTheirOwn_IsHeldToFive_WhateverOrderOrAccountTheyName()
    {
        // Arrange
        var first = new OrderAccountHarness(limiter: _limiter, orderId: "order-a");
        var second = new OrderAccountHarness(limiter: _limiter, orderId: "order-b");

        // Act
        await CreateAsync(first, PublicAddress);
        var answers = await SendPasswordsAsync(5, PublicAddress, i => "made-up-" + i);
        await CreateAsync(second, PublicAddress);

        // Assert
        Assert.Equal(1, first.EmailsSent);
        Assert.Equal([false, false, false, false, true], answers);
        Assert.Equal(0, second.EmailsSent);
    }

    // Asks for the account of the harness's order, again when there is one that waits for its link.
    private static async Task CreateAsync(OrderAccountHarness harness, string address)
    {
        await harness.CreateController(httpContext: Create(address)).Create(new OrderCreateAccountViewModel { Token = harness.Token }, returnUrl: null);

        if (harness.Created is User user)
        {
            harness.Users.Setup(manager => manager.FindByEmailAsync(harness.Order.CustomerEmail)).ReturnsAsync(user);
        }
    }

    // Sends the form of the e-mailed link with two passwords that differ, and returns which answers were refusals.
    private async Task<bool[]> SendPasswordsAsync(int count, string address, Func<int, string> getUserId)
    {
        var refusals = new List<bool>();

        for (var i = 0; i < count; i++)
        {
            var harness = new OrderAccountHarness(limiter: _limiter);
            var userId = getUserId(i);

            // Every account but a made-up one waits for its link to be followed.
            if (userId?.StartsWith("made-up", StringComparison.Ordinal) == false)
            {
                var user = new User { UserId = userId, EmailConfirmed = false };
                user.Properties[OrderAccountController.PendingOrderPropertyName] = "order-1";
                harness.Users.Setup(manager => manager.FindByIdAsync(userId)).ReturnsAsync(user);
            }

            var controller = harness.CreateController(httpContext: Create(address));
            var result = await controller.Activate(new OrderAccountActivateViewModel { UserId = userId, Code = "code-1", Password = "Password1!", ConfirmPassword = "Password2!" });

            refusals.Add(result is ViewResult && controller.ModelState[string.Empty]?.Errors.Count > 0);
        }

        return [.. refusals];
    }
}
