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

/// <summary>Alert rule of a facility.</summary>
/// <param name="ParkingFacilityId">Facility managed by the authenticated operator.</param>
/// <param name="AlertType">OCCUPANCY_HIGH (threshold = %), LONG_STAY (threshold = minutes) or ACCESS_REJECTED
/// (threshold = rejected movements in the last hour). Other types are stored but not evaluated automatically.</param>
/// <param name="Severity">Free text, for example LOW, MEDIUM, HIGH or CRITICAL.</param>
/// <param name="Threshold">Value that triggers the alert (see <paramref name="AlertType" />).</param>
/// <param name="Enabled">Only enabled rules are evaluated.</param>
public record AlertRuleInput(int ParkingFacilityId, string AlertType, string Severity, int Threshold, bool Enabled);

/// <summary>Rules that the platform uses to raise alerts automatically. Operators only, scoped to their facilities.</summary>
[ApiController, Authorize(Roles = ClaimsPrincipalExtensions.OperatorRoles), Route("api/v1/alert-rules"),
 Produces(MediaTypeNames.Application.Json), Tags("Monitoring and Alerts")]
public sealed class AlertRulesController(AppDbContext db, ExtendedAccess access) : ControllerBase
{
    /// <summary>Lists the rules of the operator's facilities (optionally of one facility).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<AlertRule>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int? parkingFacilityId, CancellationToken ct)
    {
        var owned = await access.FacilityIdsAsync(User.GetUserAccountId(), ct);
        var rows = await db.Set<AlertRule>().AsNoTracking()
            .Where(x => owned.Contains(x.ParkingFacilityId) && (!parkingFacilityId.HasValue || x.ParkingFacilityId == parkingFacilityId))
            .OrderBy(x => x.Id).ToListAsync(ct);
        return Ok(rows);
    }

    /// <summary>Returns one rule. 403 when it belongs to another operator's facility.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(AlertRule), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var row = ExtendedAccess.Existing(await db.Set<AlertRule>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct), "Alert rule");
        await access.AssertFacilityAsync(row.ParkingFacilityId, User.GetUserAccountId(), ct);
        return Ok(row);
    }

    /// <summary>Creates a rule. 409 when the facility already has a rule of the same type.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(AlertRule), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(AlertRuleInput input, CancellationToken ct)
    {
        await access.AssertFacilityAsync(input.ParkingFacilityId, User.GetUserAccountId(), ct);
        var type = NormalizeType(input.AlertType);
        ValidateThreshold(type, input.Threshold);
        if (await db.Set<AlertRule>().AnyAsync(x => x.ParkingFacilityId == input.ParkingFacilityId && x.AlertType == type, ct))
            throw DomainException.Conflict("alert-rule-exists", "The facility already has a rule of this type.");
        var row = new AlertRule { ParkingFacilityId = input.ParkingFacilityId, AlertType = type,
            Severity = NormalizeSeverity(input.Severity), Threshold = input.Threshold, Enabled = input.Enabled };
        db.Set<AlertRule>().Add(row); await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = row.Id }, row);
    }

    /// <summary>Updates the type, severity, threshold or enabled flag. The facility cannot change.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(AlertRule), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, AlertRuleInput input, CancellationToken ct)
    {
        var row = ExtendedAccess.Existing(await db.Set<AlertRule>().FindAsync(new object[] { id }, ct), "Alert rule");
        await access.AssertFacilityAsync(row.ParkingFacilityId, User.GetUserAccountId(), ct);
        if (input.ParkingFacilityId != row.ParkingFacilityId) throw DomainException.BadRequest("facility-change", "Cannot transfer an alert rule to another facility.");
        var type = NormalizeType(input.AlertType);
        ValidateThreshold(type, input.Threshold);
        if (type != row.AlertType &&
            await db.Set<AlertRule>().AnyAsync(x => x.ParkingFacilityId == row.ParkingFacilityId && x.AlertType == type, ct))
            throw DomainException.Conflict("alert-rule-exists", "The facility already has a rule of this type.");
        row.AlertType = type;
        row.Severity = NormalizeSeverity(input.Severity);
        row.Threshold = input.Threshold; row.Enabled = input.Enabled; row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); return Ok(row);
    }

    private static string NormalizeType(string? value) =>
        ExtendedRules.Required(value, "alert-type", 50).ToUpperInvariant();

    private static string NormalizeSeverity(string? value) =>
        ExtendedRules.Required(value, "severity", 12).ToUpperInvariant();

    private static void ValidateThreshold(string type, int threshold)
    {
        if (threshold < 0) throw DomainException.BadRequest("invalid-threshold", "Threshold cannot be negative.");
        if (type == AlertTypes.OccupancyHigh && threshold > 100)
            throw DomainException.BadRequest("invalid-threshold", "The occupancy threshold is a percentage between 0 and 100.");
    }
}
