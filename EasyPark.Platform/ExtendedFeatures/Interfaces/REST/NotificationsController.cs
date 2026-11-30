using System.Net.Mime;
using EasyPark.Platform.AccessControl.Domain.Model.Aggregates;
using EasyPark.Platform.ExtendedFeatures.Application;
using EasyPark.Platform.ExtendedFeatures.Domain.Model;
using EasyPark.Platform.Profiles.Domain.Model.Aggregates;
using EasyPark.Platform.Reservations.Domain.Model.Aggregates;
using EasyPark.Platform.Shared.Infrastructure.Persistence.EFC.Configuration;
using EasyPark.Platform.Shared.Interfaces.REST;
using EasyPark.Platform.Shared.Domain.Model.Exceptions;
using EasyPark.Platform.Iam.Domain.Model.Aggregates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EasyPark.Platform.ExtendedFeatures.Interfaces.REST;

/// <summary>Manual notification sent by an operator administrator.</summary>
public record NotificationInput(int RecipientId, int NotificationTemplateId, int? ReservationId, int? ParkingStayId,
    int? AlertId, string Title, string Message, string Channel);

/// <summary>Status change: SENT or READ (a read notification cannot return to SENT).</summary>
public record NotificationUpdate(string Status);

/// <summary>
///     In-app notifications of the authenticated account. The platform generates them automatically when a
///     reservation is confirmed, cancelled or expires, when an entry or exit is registered and when an alert is
///     raised.
/// </summary>
[ApiController, Authorize, Route("api/v1/notifications"), Produces(MediaTypeNames.Application.Json), Tags("Notifications")]
public sealed class NotificationsController(AppDbContext db, ExtendedAccess access) : ControllerBase
{
    /// <summary>Lists the notifications of the authenticated account, newest first. Optional <c>status</c> filter.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Notification>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] int? recipientId, [FromQuery] string? status, CancellationToken ct)
    {
        var mine = User.GetUserAccountId();
        if (recipientId.HasValue && recipientId.Value != mine)
            throw DomainException.Forbidden("notification-forbidden", "Cannot inspect another account's notifications.");
        var normalizedStatus = status?.Trim().ToUpperInvariant();
        return Ok(await db.Set<Notification>().AsNoTracking()
            .Where(x => x.RecipientId == mine && (normalizedStatus == null || x.Status == normalizedStatus))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct));
    }

    /// <summary>Returns one notification of the authenticated account (404 for other accounts).</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(Notification), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(ExtendedAccess.Existing(
        await db.Set<Notification>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.RecipientId == User.GetUserAccountId(), ct), "Notification"));

    /// <summary>
    ///     Sends a manual notification. The recipient must be the administrator or a driver with a reservation in
    ///     one of the administrator's facilities; the referenced reservation, stay and alert must also belong to
    ///     those facilities.
    /// </summary>
    [HttpPost, Authorize(Roles = "OPERATOR_ADMIN")]
    [ProducesResponseType(typeof(Notification), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(NotificationInput input, CancellationToken ct)
    {
        var me = User.GetUserAccountId();
        if (!await db.Set<UserAccount>().AnyAsync(x => x.Id == input.RecipientId, ct))
            throw DomainException.NotFound("recipient-not-found", "Recipient does not exist.");
        if (!await db.Set<NotificationTemplate>().AnyAsync(x => x.Id == input.NotificationTemplateId, ct))
            throw DomainException.NotFound("template-not-found", "Template does not exist.");

        var owned = await access.FacilityIdsAsync(me, ct);
        if (input.RecipientId != me)
        {
            var isCustomer = await (from reservation in db.Set<Reservation>()
                                    join profile in db.Set<Profile>() on reservation.DriverProfileId equals profile.Id
                                    where profile.UserAccountId == input.RecipientId &&
                                          owned.Contains(reservation.ParkingFacilityId)
                                    select reservation.Id).AnyAsync(ct);
            if (!isCustomer)
                throw DomainException.Forbidden("notification-forbidden",
                    "You can only notify drivers with reservations in your facilities.");
        }
        if (input.ReservationId.HasValue && !await db.Set<Reservation>().AnyAsync(
                x => x.Id == input.ReservationId && owned.Contains(x.ParkingFacilityId), ct))
            throw DomainException.Forbidden("notification-forbidden", "The reservation does not belong to your facilities.");
        if (input.ParkingStayId.HasValue && !await db.Set<ParkingStay>().AnyAsync(
                x => x.Id == input.ParkingStayId && owned.Contains(x.ParkingFacilityId), ct))
            throw DomainException.Forbidden("notification-forbidden", "The parking stay does not belong to your facilities.");
        if (input.AlertId.HasValue && !await db.Set<Alert>().AnyAsync(
                x => x.Id == input.AlertId && owned.Contains(x.ParkingFacilityId), ct))
            throw DomainException.Forbidden("notification-forbidden", "The alert does not belong to your facilities.");

        var row = new Notification { RecipientId = input.RecipientId, NotificationTemplateId = input.NotificationTemplateId,
            ReservationId = input.ReservationId, ParkingStayId = input.ParkingStayId, AlertId = input.AlertId,
            Title = ExtendedRules.Required(input.Title, "title", 250), Message = ExtendedRules.Required(input.Message, "message", 2000),
            Channel = ExtendedRules.Required(input.Channel, "channel", 24).ToUpperInvariant() };
        db.Set<Notification>().Add(row); await db.SaveChangesAsync(ct);
        return Created($"/api/v1/notifications/{row.Id}", row);
    }

    /// <summary>Marks a notification of the authenticated account as READ (or keeps it SENT).</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(Notification), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, NotificationUpdate input, CancellationToken ct)
    {
        var row = ExtendedAccess.Existing(await db.Set<Notification>().FirstOrDefaultAsync(
            x => x.Id == id && x.RecipientId == User.GetUserAccountId(), ct), "Notification");
        var status = input.Status?.Trim().ToUpperInvariant();
        if (status is not ("READ" or "SENT"))
            throw DomainException.BadRequest("invalid-notification-status", "Allowed values: SENT or READ.");
        if (row.Status == "READ" && status == "SENT")
            throw DomainException.Conflict("notification-read", "A read notification cannot return to SENT.");
        row.Status = status;
        if (status == "READ" && row.ReadAt is null) row.ReadAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); return Ok(row);
    }
}
