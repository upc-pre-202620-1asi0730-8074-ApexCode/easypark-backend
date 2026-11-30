using EasyPark.Platform.ExtendedFeatures.Application;
using EasyPark.Platform.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EasyPark.Platform.ExtendedFeatures.Interfaces.REST;

public record RefreshSessionInput(string? RefreshToken);

/// <summary>Session renewal, revocation and device/session listing.</summary>
[ApiController, Authorize, Route("api/v1/sessions"), Tags("IAM Sessions")]
public sealed class SessionsController(SessionsService sessions) : ControllerBase
{
    /// <summary>Issues a refresh token for the authenticated account (shown only once).</summary>
    [HttpPost]
    public async Task<IActionResult> Issue(CancellationToken ct) =>
        Ok(await sessions.IssueAsync(User.GetUserAccountId(), ct));

    /// <summary>Exchanges a refresh token for a new access token and a new refresh token (rotation; a reused token is rejected with 401).</summary>
    [HttpPost("refresh"), AllowAnonymous]
    public async Task<IActionResult> Refresh(RefreshSessionInput input, CancellationToken ct) =>
        Ok(await sessions.RefreshAsync(input.RefreshToken, ct));

    /// <summary>Revokes one refresh token of the authenticated account (sign-out). Returns 204.</summary>
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(RefreshSessionInput input, CancellationToken ct)
    {
        await sessions.RevokeAsync(User.GetUserAccountId(), input.RefreshToken, ct);
        return NoContent();
    }

    /// <summary>Lists the active sessions (refresh tokens) of the authenticated account, without the token value.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await sessions.ListAsync(User.GetUserAccountId(), ct));

    /// <summary>Revokes a session of the authenticated account by id. Returns 204.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await sessions.RevokeByIdAsync(User.GetUserAccountId(), id, ct);
        return NoContent();
    }
}
