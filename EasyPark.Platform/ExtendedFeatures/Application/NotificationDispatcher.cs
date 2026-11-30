using EasyPark.Platform.ExtendedFeatures.Domain.Model;
using EasyPark.Platform.Profiles.Domain.Model.Aggregates;
using EasyPark.Platform.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace EasyPark.Platform.ExtendedFeatures.Application;

/// <summary>Optional references stored with an automatic notification.</summary>
public sealed record NotificationLinks(
    int? ReservationId = null,
    int? ParkingStayId = null,
    int? AlertId = null,
    string? Detail = null);

/// <summary>
///     Sends the in-app notifications produced by the platform (reservations, gate movements and alerts).
///     The message is built from the <c>notification_templates</c> row of the requested type and the configured
///     locale (<c>Notifications:DefaultLocale</c>, "es" by default, falling back to "en").
/// </summary>
public interface INotificationDispatcher
{
    /// <summary>Notifies the owner (user account) of a profile. Profiles without account are ignored.</summary>
    Task NotifyProfileAsync(int profileId, string type, NotificationLinks links,
        CancellationToken cancellationToken = default);

    /// <summary>Notifies a user account.</summary>
    Task NotifyUserAsync(int userAccountId, string type, NotificationLinks links,
        CancellationToken cancellationToken = default);
}

/// <summary>
///     Notification types generated automatically by the platform. They match the seeded templates.
/// </summary>
public static class NotificationTypes
{
    public const string ReservationConfirmed = "RESERVATION_CONFIRMED";
    public const string ReservationCancelled = "RESERVATION_CANCELLED";
    public const string ReservationExpired = "RESERVATION_EXPIRED";
    public const string CheckInConfirmed = "CHECK_IN_CONFIRMED";
    public const string CheckOutConfirmed = "CHECK_OUT_CONFIRMED";
    public const string AlertRaised = "ALERT_RAISED";
}

/// <summary>
///     EF Core implementation. A notification is a side effect: if it cannot be stored, the error is logged and the
///     business operation that triggered it is not rolled back.
/// </summary>
public sealed class NotificationDispatcher(
    AppDbContext db,
    IConfiguration configuration,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    public const string InAppChannel = "IN_APP";

    public async Task NotifyProfileAsync(int profileId, string type, NotificationLinks links,
        CancellationToken cancellationToken = default)
    {
        var userAccountId = await db.Set<Profile>().AsNoTracking()
            .Where(profile => profile.Id == profileId)
            .Select(profile => (int?)profile.UserAccountId)
            .FirstOrDefaultAsync(cancellationToken);
        if (userAccountId is null) return;
        await NotifyUserAsync(userAccountId.Value, type, links, cancellationToken);
    }

    public async Task NotifyUserAsync(int userAccountId, string type, NotificationLinks links,
        CancellationToken cancellationToken = default)
    {
        Notification? notification = null;
        try
        {
            var template = await FindTemplateAsync(type, cancellationToken);
            if (template is null)
            {
                logger.LogWarning("Notification template {Type} not found; notification skipped", type);
                return;
            }

            var message = string.IsNullOrWhiteSpace(links.Detail)
                ? template.BodyTemplate
                : $"{template.BodyTemplate} {links.Detail.Trim()}";
            notification = new Notification
            {
                RecipientId = userAccountId,
                NotificationTemplateId = template.Id,
                ReservationId = links.ReservationId,
                ParkingStayId = links.ParkingStayId,
                AlertId = links.AlertId,
                Title = Truncate(template.TitleTemplate, 250),
                Message = Truncate(message, 2000),
                Channel = InAppChannel,
                Status = "SENT",
                CreatedAt = DateTime.UtcNow,
                SentAt = DateTime.UtcNow
            };
            db.Set<Notification>().Add(notification);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (notification is not null) db.Entry(notification).State = EntityState.Detached;
            logger.LogWarning(exception, "Notification {Type} for account {UserAccountId} could not be stored",
                type, userAccountId);
        }
    }

    private async Task<NotificationTemplate?> FindTemplateAsync(string type, CancellationToken cancellationToken)
    {
        var locale = configuration["Notifications:DefaultLocale"] ?? "es";
        var templates = await db.Set<NotificationTemplate>().AsNoTracking()
            .Where(template => template.Type == type)
            .ToListAsync(cancellationToken);
        return templates.FirstOrDefault(template => template.Locale == locale)
               ?? templates.FirstOrDefault(template => template.Locale == "en")
               ?? templates.FirstOrDefault();
    }

    private static string Truncate(string value, int length)
    {
        return value.Length <= length ? value : value[..length];
    }
}
