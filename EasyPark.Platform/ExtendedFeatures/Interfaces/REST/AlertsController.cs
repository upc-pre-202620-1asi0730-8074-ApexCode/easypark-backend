using System.Net.Mime;
using EasyPark.Platform.ExtendedFeatures.Application;
using EasyPark.Platform.ExtendedFeatures.Domain.Model;
using EasyPark.Platform.Shared.Infrastructure.Persistence.EFC.Configuration;
using EasyPark.Platform.Shared.Interfaces.REST;
using EasyPark.Platform.Shared.Domain.Model.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EasyPark.Platform.ExtendedFeatures.Interfaces.REST;

/// <summary>Manual alert registered by an operator.</summary>
public record AlertInput(int ParkingFacilityId, string AlertType, string Severity, int? ContextValue, int? ParkingStayId, int? AccessMovementId);

/// <summary>Status change of an alert: ACTIVE or RESOLVED (a resolved alert cannot be reopened).</summary>
public record AlertUpdate(string Status, string? Note);

/// <summary>
///     Alerts of the operator's facilities. They are raised automatically from the alert rules (every minute and
///     after each gate movement) or manually, and are resolved by the operator or automatically.
/// </summary>
[ApiController, Authorize(Roles = ClaimsPrincipalExtensions.OperatorRoles), Route("api/v1/alerts"),
 Produces(MediaTypeNames.Application.Json), Tags("Monitoring and Alerts")]
public sealed class AlertsController(AppDbContext db, ExtendedAccess access, AlertEvaluationService evaluation) : ControllerBase
{
    /// <summary>Lists alerts, newest first. Optional filters: <c>parkingFacilityId</c> and <c>status</c> (ACTIVE/RESOLVED).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Alert>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int? parkingFacilityId, [FromQuery] string? status, CancellationToken ct)
    {
        var owned = await access.FacilityIdsAsync(User.GetUserAccountId(), ct);
        var normalizedStatus = status?.Trim().ToUpperInvariant();
        return Ok(await db.Set<Alert>().AsNoTracking().Where(x => owned.Contains(x.ParkingFacilityId) &&
          (!parkingFacilityId.HasValue || x.ParkingFacilityId == parkingFacilityId) &&
          (normalizedStatus == null || x.Status == normalizedStatus)).OrderByDescending(x => x.CreatedAt).ToListAsync(ct));
    }

    /// <summary>Returns one alert of the operator's facilities.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(Alert), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var row = ExtendedAccess.Existing(await db.Set<Alert>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct), "Alert");
        await access.AssertFacilityAsync(row.ParkingFacilityId, User.GetUserAccountId(), ct);
        return Ok(row);
    }

    /// <summary>Registers a manual alert. The stay and movement, when given, must belong to the facility.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Alert), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(AlertInput input, CancellationToken ct)
    {
        await access.AssertFacilityAsync(input.ParkingFacilityId, User.GetUserAccountId(), ct);
        if (input.ParkingStayId.HasValue && !await db.Set<EasyPark.Platform.AccessControl.Domain.Model.Aggregates.ParkingStay>().AnyAsync(
            x => x.Id == input.ParkingStayId && x.ParkingFacilityId == input.ParkingFacilityId, ct))
            throw DomainException.BadRequest("invalid-stay", "Stay does not belong to the facility.");
        if (input.AccessMovementId.HasValue && !await db.Set<EasyPark.Platform.AccessControl.Domain.Model.Aggregates.AccessMovement>().AnyAsync(
            x => x.Id == input.AccessMovementId && x.ParkingFacilityId == input.ParkingFacilityId, ct))
            throw DomainException.BadRequest("invalid-movement", "Movement does not belong to the facility.");
        var row = new Alert { ParkingFacilityId = input.ParkingFacilityId,
            AlertType = ExtendedRules.Required(input.AlertType, "alert-type", 50).ToUpperInvariant(),
            Severity = ExtendedRules.Required(input.Severity, "severity", 12).ToUpperInvariant(),
            ContextValue = input.ContextValue, ParkingStayId = input.ParkingStayId, AccessMovementId = input.AccessMovementId };
        db.Set<Alert>().Add(row); await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = row.Id }, row);
    }

    /// <summary>Resolves an alert (status RESOLVED) or updates its note. 409 when reopening a resolved alert.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(Alert), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, AlertUpdate input, CancellationToken ct)
    {
        var row = ExtendedAccess.Existing(await db.Set<Alert>().FindAsync(new object[] { id }, ct), "Alert");
        await access.AssertFacilityAsync(row.ParkingFacilityId, User.GetUserAccountId(), ct);
        var status = input.Status?.Trim().ToUpperInvariant();
        if (status != "RESOLVED" && status != "ACTIVE")
            throw DomainException.BadRequest("invalid-status", "Allowed values: ACTIVE or RESOLVED.");
        if (row.Status == "RESOLVED" && status == "ACTIVE")
            throw DomainException.Conflict("alert-resolved", "A resolved alert cannot be reopened.");
        var note = input.Note?.Trim();
        if (note?.Length > 500) throw DomainException.BadRequest("invalid-note", "Note is too long.");
        row.Status = status; row.Note = note;
        if (row.Status == "RESOLVED" && row.ResolvedAt is null)
        { row.ResolvedAt = DateTime.UtcNow; row.ResolvedBy = User.GetUserAccountId(); }
        await db.SaveChangesAsync(ct); return Ok(row);
    }

    /// <summary>
    ///     Evaluates the enabled rules of a facility now (the platform also does it periodically) and returns how
    ///     many alerts were raised and resolved.
    /// </summary>
    [HttpPost("evaluation")]
    [ProducesResponseType(typeof(AlertEvaluationResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> Evaluate([FromQuery] int parkingFacilityId, CancellationToken ct)
    {
        await access.AssertFacilityAsync(parkingFacilityId, User.GetUserAccountId(), ct);
        return Ok(await evaluation.EvaluateFacilityAsync(parkingFacilityId, ct));
    }
}
