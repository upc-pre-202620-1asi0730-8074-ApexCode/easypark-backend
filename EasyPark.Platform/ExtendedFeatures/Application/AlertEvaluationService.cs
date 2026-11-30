using EasyPark.Platform.AccessControl.Domain.Model.Aggregates;
using EasyPark.Platform.AccessControl.Domain.Model.ValueObjects;
using EasyPark.Platform.ExtendedFeatures.Domain.Model;
using EasyPark.Platform.ParkingManagement.Domain.Model.Aggregates;
using EasyPark.Platform.ParkingManagement.Domain.Model.ValueObjects;
using EasyPark.Platform.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace EasyPark.Platform.ExtendedFeatures.Application;

/// <summary>Alert types that the platform evaluates automatically from the operational data.</summary>
public static class AlertTypes
{
    /// <summary>Occupied spots of the facility reach <c>threshold</c> percent (0-100).</summary>
    public const string OccupancyHigh = "OCCUPANCY_HIGH";

    /// <summary>An open parking stay lasts <c>threshold</c> minutes or more.</summary>
    public const string LongStay = "LONG_STAY";

    /// <summary>
    ///     The gate rejected (or sent to review) <c>threshold</c> movements or more during the last hour
    ///     (a threshold of 0 behaves as 1).
    /// </summary>
    public const string AccessRejected = "ACCESS_REJECTED";

    public static readonly IReadOnlyList<string> Evaluated = new[] { OccupancyHigh, LongStay, AccessRejected };
}

/// <summary>Result of an evaluation run.</summary>
public sealed record AlertEvaluationResult(int Raised, int Resolved);

/// <summary>
///     Evaluates the enabled <see cref="AlertRule" /> rows of a facility against real data (spots, open stays and
///     gate movements), raises <see cref="Alert" /> rows, resolves the ones whose condition no longer holds and
///     notifies the facility operator. Idempotent: it never duplicates an ACTIVE alert for the same condition.
/// </summary>
public sealed class AlertEvaluationService(
    AppDbContext db,
    INotificationDispatcher notifications,
    ILogger<AlertEvaluationService> logger)
{
    private static readonly TimeSpan RejectionWindow = TimeSpan.FromHours(1);

    /// <summary>Evaluates every facility that has at least one enabled rule.</summary>
    public async Task<AlertEvaluationResult> EvaluateAllAsync(CancellationToken cancellationToken = default)
    {
        var facilityIds = await db.Set<AlertRule>().AsNoTracking()
            .Where(rule => rule.Enabled)
            .Select(rule => rule.ParkingFacilityId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var raised = 0;
        var resolved = 0;
        foreach (var facilityId in facilityIds)
        {
            var result = await EvaluateFacilityAsync(facilityId, cancellationToken);
            raised += result.Raised;
            resolved += result.Resolved;
        }

        return new AlertEvaluationResult(raised, resolved);
    }

    /// <summary>Evaluates the rules of one facility at the current instant.</summary>
    public async Task<AlertEvaluationResult> EvaluateFacilityAsync(int facilityId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var rules = await db.Set<AlertRule>().AsNoTracking()
            .Where(rule => rule.ParkingFacilityId == facilityId && rule.Enabled)
            .ToListAsync(cancellationToken);
        if (rules.Count == 0) return new AlertEvaluationResult(0, 0);

        var raised = new List<Alert>();
        var resolved = 0;
        foreach (var rule in rules)
        {
            switch (rule.AlertType.Trim().ToUpperInvariant())
            {
                case AlertTypes.OccupancyHigh:
                    resolved += await EvaluateOccupancyAsync(rule, now, raised, cancellationToken);
                    break;
                case AlertTypes.LongStay:
                    resolved += await EvaluateLongStaysAsync(rule, now, raised, cancellationToken);
                    break;
                case AlertTypes.AccessRejected:
                    await EvaluateRejectionsAsync(rule, now, raised, cancellationToken);
                    break;
            }
        }

        if (raised.Count == 0 && resolved == 0) return new AlertEvaluationResult(0, 0);
        db.Set<Alert>().AddRange(raised);
        await db.SaveChangesAsync(cancellationToken);

        if (raised.Count > 0)
        {
            var operatorProfileId = await db.Set<ParkingFacility>().AsNoTracking()
                .Where(facility => facility.Id == facilityId)
                .Select(facility => facility.OperatorProfileId)
                .FirstAsync(cancellationToken);
            foreach (var alert in raised)
                await notifications.NotifyProfileAsync(operatorProfileId, NotificationTypes.AlertRaised,
                    new NotificationLinks(AlertId: alert.Id, ParkingStayId: alert.ParkingStayId,
                        Detail: $"{alert.AlertType} ({alert.Severity}): {alert.ContextValue}."),
                    cancellationToken);
            logger.LogInformation("{Count} alert(s) raised for facility {FacilityId}", raised.Count, facilityId);
        }

        return new AlertEvaluationResult(raised.Count, resolved);
    }

    private async Task<int> EvaluateOccupancyAsync(AlertRule rule, DateTime now, List<Alert> raised,
        CancellationToken cancellationToken)
    {
        var statuses = await db.Set<ParkingSpot>().AsNoTracking()
            .Where(spot => spot.FacilityId == rule.ParkingFacilityId)
            .Select(spot => spot.Status)
            .ToListAsync(cancellationToken);
        var percent = statuses.Count == 0
            ? 0
            : (int)Math.Floor(statuses.Count(status => status == SpotStatus.Occupied) * 100m / statuses.Count);

        var active = await ActiveAlerts(rule).ToListAsync(cancellationToken);
        if (statuses.Count > 0 && percent >= rule.Threshold)
        {
            if (active.Count == 0) raised.Add(NewAlert(rule, percent, now));
            return 0;
        }

        foreach (var alert in active) Resolve(alert, now, $"Auto-resolved: occupancy {percent}%.");
        return active.Count;
    }

    private async Task<int> EvaluateLongStaysAsync(AlertRule rule, DateTime now, List<Alert> raised,
        CancellationToken cancellationToken)
    {
        var limit = now.AddMinutes(-Math.Max(1, rule.Threshold));
        var longStays = await db.Set<ParkingStay>().AsNoTracking()
            .Where(stay => stay.ParkingFacilityId == rule.ParkingFacilityId && stay.ExitMovementId == null &&
                           stay.StartedAt <= limit)
            .Select(stay => new { stay.Id, stay.StartedAt })
            .ToListAsync(cancellationToken);
        var type = rule.AlertType.Trim().ToUpperInvariant();
        var alerted = await db.Set<Alert>().AsNoTracking()
            .Where(alert => alert.ParkingFacilityId == rule.ParkingFacilityId && alert.AlertType == type &&
                            alert.ParkingStayId != null)
            .Select(alert => alert.ParkingStayId!.Value)
            .ToListAsync(cancellationToken);
        foreach (var stay in longStays.Where(stay => !alerted.Contains(stay.Id)))
        {
            var alert = NewAlert(rule, (int)(now - stay.StartedAt).TotalMinutes, now);
            alert.ParkingStayId = stay.Id;
            raised.Add(alert);
        }

        // Alerts of stays that are already closed are resolved automatically.
        var closedIds = await db.Set<ParkingStay>().AsNoTracking()
            .Where(stay => stay.ParkingFacilityId == rule.ParkingFacilityId && stay.ExitMovementId != null)
            .Select(stay => stay.Id)
            .ToListAsync(cancellationToken);
        var toResolve = await ActiveAlerts(rule)
            .Where(alert => alert.ParkingStayId != null && closedIds.Contains(alert.ParkingStayId.Value))
            .ToListAsync(cancellationToken);
        foreach (var alert in toResolve) Resolve(alert, now, "Auto-resolved: the vehicle left the facility.");
        return toResolve.Count;
    }

    private async Task EvaluateRejectionsAsync(AlertRule rule, DateTime now, List<Alert> raised,
        CancellationToken cancellationToken)
    {
        var from = now - RejectionWindow;
        var rejected = await db.Set<AccessMovement>().AsNoTracking()
            .Where(movement => movement.ParkingFacilityId == rule.ParkingFacilityId && movement.OccurredAt >= from &&
                               (movement.Status == MovementStatus.Rejected ||
                                movement.Status == MovementStatus.UnderReview))
            .OrderByDescending(movement => movement.OccurredAt)
            .Select(movement => movement.Id)
            .ToListAsync(cancellationToken);
        if (rejected.Count < Math.Max(1, rule.Threshold)) return;

        // One alert per rejected movement that has not been alerted yet.
        var latest = rejected[0];
        if (await db.Set<Alert>().AnyAsync(alert => alert.AccessMovementId == latest, cancellationToken)) return;
        var alert = NewAlert(rule, rejected.Count, now);
        alert.AccessMovementId = latest;
        raised.Add(alert);
    }

    private IQueryable<Alert> ActiveAlerts(AlertRule rule)
    {
        var type = rule.AlertType.Trim().ToUpperInvariant();
        return db.Set<Alert>().Where(alert => alert.ParkingFacilityId == rule.ParkingFacilityId &&
                                              alert.AlertType == type && alert.Status == "ACTIVE");
    }

    private static Alert NewAlert(AlertRule rule, int contextValue, DateTime now)
    {
        return new Alert
        {
            ParkingFacilityId = rule.ParkingFacilityId,
            AlertType = rule.AlertType.Trim().ToUpperInvariant(),
            Severity = rule.Severity,
            Status = "ACTIVE",
            ContextValue = contextValue,
            CreatedAt = now
        };
    }

    private static void Resolve(Alert alert, DateTime now, string note)
    {
        alert.Status = "RESOLVED";
        alert.ResolvedAt = now;
        alert.Note = note;
    }
}
