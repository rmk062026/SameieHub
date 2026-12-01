using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using SameieHub.Tests.Fakes;
using SameieHub.Web.Hosting;

namespace SameieHub.Tests.Startup;

/// <summary>An open page must stop working when the session that opened its connection expires.</summary>
public class SessionCircuitHandlerTests
{
    private readonly ManualTimeProvider _clock = new(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
    private readonly RecordingNavigationManager _navigation = new();

    private sealed class RecordingNavigationManager : NavigationManager
    {
        public RecordingNavigationManager()
        {
            Initialize("http://127.0.0.1:5000/", "http://127.0.0.1:5000/moter/1");
        }

        public List<(string Uri, bool ForceLoad)> Navigations { get; } = [];

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            Navigations.Add((uri, options.ForceLoad));
        }
    }

    private sealed class FixedUser(string? sessionId) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            Claim[] claims = sessionId == null ? [] : [new Claim(AccessSession.SessionIdClaim, sessionId)];

            return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims))));
        }
    }

    private static string StartSession(AccessSession session)
    {
        Assert.True(session.TryRedeemLaunchCode(session.CreateLaunchCode(), out var token));

        return token;
    }

    /// <summary>Returns a function that sends one message through the handler and tells whether it reached the page.</summary>
    private Func<Task<bool>> Connect(AccessSession session, string? sessionId)
    {
        var handler = new SessionCircuitHandler(session, new FixedUser(sessionId), _navigation);
        var delivered = 0;
        var pipeline = handler.CreateInboundActivityHandler(_ =>
        {
            delivered++;

            return Task.CompletedTask;
        });

        return async () =>
        {
            var before = delivered;
            await pipeline(null!);

            return delivered > before;
        };
    }

    [Fact]
    public async Task MessagesAreDelivered_WhileTheSessionIsValid()
    {
        var session = new AccessSession(_clock);
        var send = Connect(session, AccessSession.SessionIdOf(StartSession(session)));

        _clock.Advance(AccessSession.SessionLifetime - TimeSpan.FromSeconds(1));

        Assert.True(await send());
        Assert.Empty(_navigation.Navigations);
    }

    [Fact]
    public async Task AfterExpiry_MessagesAreDropped_AndThePageIsReloadedOnce()
    {
        var session = new AccessSession(_clock);
        var send = Connect(session, AccessSession.SessionIdOf(StartSession(session)));
        Assert.True(await send());

        _clock.Advance(AccessSession.SessionLifetime);

        Assert.False(await send());
        Assert.False(await send());
        Assert.Equal([("http://127.0.0.1:5000/moter/1", true)], _navigation.Navigations);
    }

    [Fact]
    public async Task ANewerSession_DoesNotKeepAnOldConnectionAlive()
    {
        var session = new AccessSession(_clock);
        var send = Connect(session, AccessSession.SessionIdOf(StartSession(session)));
        _clock.Advance(AccessSession.SessionLifetime - TimeSpan.FromHours(1));
        StartSession(session);

        _clock.Advance(TimeSpan.FromHours(2));

        Assert.True(session.HasValidSession());
        Assert.False(await send());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-session")]
    public async Task AConnectionWithoutAKnownSession_IsRefused(string? sessionId)
    {
        var session = new AccessSession(_clock);
        StartSession(session);

        Assert.False(await Connect(session, sessionId)());
    }

    [Fact]
    public void TheSessionId_IsNotTheCookieValue()
    {
        var session = new AccessSession(_clock);
        var token = StartSession(session);

        Assert.NotEqual(token, AccessSession.SessionIdOf(token));
        Assert.False(session.IsValidSession(AccessSession.SessionIdOf(token)));
    }

    [Fact]
    public async Task TheGuard_PutsTheSessionIdOnAnAllowedRequest()
    {
        var session = new AccessSession(_clock);
        var token = StartSession(session);
        var context = new DefaultHttpContext();
        context.Request.Path = "/_blazor";
        context.Request.Host = new HostString("127.0.0.1", 5000);
        context.Request.Headers.Cookie = $"{AccessGuardMiddleware.CookieName(context)}={token}";
        string? seen = null;
        var guard = new AccessGuardMiddleware(
            inner =>
            {
                seen = inner.User.FindFirst(AccessSession.SessionIdClaim)?.Value;

                return Task.CompletedTask;
            },
            session);

        await guard.InvokeAsync(context);

        Assert.Equal(AccessSession.SessionIdOf(token), seen);
    }
}
