using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace SameieHub.Web.Hosting;

/// <summary>
/// In Windows mode, checks for every message from an open page that the session which opened its connection is still valid. The
/// access guard only sees the request that opens the connection, so without this an open page could go on reading and changing data
/// after its session had expired. A refused message is dropped, and the page is reloaded once, so the guard answers «Ingen tilgang».
/// What the page already shows stays on the screen until then.
/// </summary>
/// <remarks>The guard puts the id of the session on the request, and Blazor keeps that user for the lifetime of the connection.</remarks>
internal sealed class SessionCircuitHandler : CircuitHandler
{
    private readonly AccessSession _session;
    private readonly AuthenticationStateProvider _authentication;
    private readonly NavigationManager _navigation;
    private bool _reloadRequested;

    public SessionCircuitHandler(AccessSession session, AuthenticationStateProvider authentication, NavigationManager navigation)
    {
        _session = session;
        _authentication = authentication;
        _navigation = navigation;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next)
    {
        return async activity =>
        {
            // Read for every message and not when the connection opens, because opening the connection is itself such a message.
            var state = await _authentication.GetAuthenticationStateAsync();
            if (_session.IsValidSessionId(state.User.FindFirst(AccessSession.SessionIdClaim)?.Value))
            {
                await next(activity);

                return;
            }

            // The reload itself is answered by the page with new messages, so it is only asked for once.
            if (!_reloadRequested)
            {
                _reloadRequested = true;
                _navigation.NavigateTo(_navigation.Uri, forceLoad: true);
            }
        };
    }
}
