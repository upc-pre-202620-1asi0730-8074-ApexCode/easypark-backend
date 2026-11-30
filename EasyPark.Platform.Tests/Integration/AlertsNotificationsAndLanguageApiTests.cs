using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EasyPark.Platform.ExtendedFeatures.Infrastructure.Persistence.EFC.Seeding;
using EasyPark.Platform.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyPark.Platform.Tests.Integration;

/// <summary>
///     Sprint 4: automatic notifications (reservations and gate movements), automatic alerts from the alert rules
///     with real data, authorization of the new endpoints and English/Spanish error messages.
/// </summary>
public class AlertsNotificationsAndLanguageApiTests : IClassFixture<EasyParkApiFactory>
{
    private readonly EasyParkApiFactory _factory;

    public AlertsNotificationsAndLanguageApiTests(EasyParkApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        ExtendedFeaturesSeeder.SeedTemplatesAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>())
            .GetAwaiter().GetResult();
    }

    private static string NewCarPlate() => $"N{Random.Shared.Next(10, 99)}-{Random.Shared.Next(100, 999)}";

    private async Task<(HttpClient client, int facilityId, int spotId)> CreateOperatorAsync(int spots = 2)
    {
        var client = _factory.CreateClient();
        var (_, token) = await client.SignUpAndSignInAsync(ApiClientExtensions.UniqueEmail("op"), "OPERATOR_ADMIN");
        client.WithToken(token);
        var operatorProfileId = await client.CreateProfileAsync("Operador", companyName: "Alertas SAC");
        var facility = await client.PostAsJsonAsync("/api/v1/parking-facilities", new
        {
            operatorProfileId, name = "Sede alertas", address = "Av. Alertas 1", latitude = -12.1m,
            longitude = -77.0m, hourlyRate = 6m, openTime = "00:00", closeTime = "23:59", status = "ACTIVE"
        });
        Assert.Equal(HttpStatusCode.Created, facility.StatusCode);
        var facilityId = (await facility.ReadJsonAsync()).GetProperty("id").GetInt32();
        var firstSpotId = 0;
        for (var index = 1; index <= spots; index++)
        {
            var spot = await client.PostAsJsonAsync("/api/v1/parking-spots",
                new { facilityId, code = $"N-{index:00}", level = 1, spotType = "CAR" });
            Assert.Equal(HttpStatusCode.Created, spot.StatusCode);
            if (firstSpotId == 0) firstSpotId = (await spot.ReadJsonAsync()).GetProperty("id").GetInt32();
        }

        return (client, facilityId, firstSpotId);
    }

    private async Task<(HttpClient client, int profileId, int vehicleId, string plate)> CreateDriverAsync()
    {
        var client = _factory.CreateClient();
        var (_, token) = await client.SignUpAndSignInAsync(ApiClientExtensions.UniqueEmail("drv"), "DRIVER");
        client.WithToken(token);
        var profileId = await client.CreateProfileAsync("Conductor");
        var plate = NewCarPlate();
        var vehicle = await client.PostAsJsonAsync("/api/v1/vehicles",
            new { profileId, plateNumber = plate, vehicleType = "CAR", isDefault = true });
        Assert.Equal(HttpStatusCode.Created, vehicle.StatusCode);
        return (client, profileId, (await vehicle.ReadJsonAsync()).GetProperty("id").GetInt32(), plate);
    }

    private static async Task<int> ReserveAsync(HttpClient driver, int profileId, int vehicleId, int facilityId)
    {
        var response = await driver.PostAsJsonAsync("/api/v1/reservations", new
        {
            driverProfileId = profileId, vehicleId, parkingFacilityId = facilityId,
            startAt = DateTime.UtcNow.AddMinutes(5), durationMinutes = 60
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> GateAsync(HttpClient operatorClient, int facilityId, string plate, string type)
    {
        var response = await operatorClient.PostAsJsonAsync("/api/v1/access-movements",
            new { parkingFacilityId = facilityId, plateNumber = plate, movementType = type, registrationMethod = "MANUAL" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    private static async Task<List<JsonElement>> NotificationsAsync(HttpClient client)
    {
        var body = await (await client.GetAsync("/api/v1/notifications")).ReadJsonAsync();
        return body.EnumerateArray().ToList();
    }

    private static async Task<List<JsonElement>> AlertsAsync(HttpClient client, int facilityId)
    {
        var body = await (await client.GetAsync($"/api/v1/alerts?parkingFacilityId={facilityId}")).ReadJsonAsync();
        return body.EnumerateArray().ToList();
    }

    [Fact]
    public async Task Reservation_and_gate_movements_generate_driver_notifications()
    {
        var (operatorClient, facilityId, _) = await CreateOperatorAsync();
        var (driver, profileId, vehicleId, plate) = await CreateDriverAsync();

        var reservationId = await ReserveAsync(driver, profileId, vehicleId, facilityId);
        var afterReservation = await NotificationsAsync(driver);
        var confirmed = Assert.Single(afterReservation);
        Assert.Equal("Reserva confirmada", confirmed.GetProperty("title").GetString());
        Assert.Equal(reservationId, confirmed.GetProperty("reservationId").GetInt32());
        Assert.Equal("SENT", confirmed.GetProperty("status").GetString());

        await GateAsync(operatorClient, facilityId, plate, "ENTRY");
        await GateAsync(operatorClient, facilityId, plate, "EXIT");
        var all = await NotificationsAsync(driver);
        Assert.Equal(3, all.Count);
        Assert.Contains(all, item => item.GetProperty("title").GetString() == "Ingreso registrado");
        var exit = all.Single(item => item.GetProperty("title").GetString() == "Salida registrada");
        Assert.Contains("PEN", exit.GetProperty("message").GetString());
        Assert.True(exit.GetProperty("parkingStayId").GetInt32() > 0);

        // The driver marks it as read; a read notification cannot go back to SENT.
        var id = exit.GetProperty("id").GetInt32();
        var read = await driver.PutAsJsonAsync($"/api/v1/notifications/{id}", new { status = "READ" });
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var back = await driver.PutAsJsonAsync($"/api/v1/notifications/{id}", new { status = "SENT" });
        Assert.Equal(HttpStatusCode.Conflict, back.StatusCode);
    }

    [Fact]
    public async Task Cancelled_reservation_notifies_the_driver()
    {
        var (_, facilityId, _) = await CreateOperatorAsync();
        var (driver, profileId, vehicleId, _) = await CreateDriverAsync();
        var reservationId = await ReserveAsync(driver, profileId, vehicleId, facilityId);

        var cancel = await driver.PostAsync($"/api/v1/reservations/{reservationId}/cancellation", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Contains(await NotificationsAsync(driver),
            item => item.GetProperty("title").GetString() == "Reserva cancelada" &&
                    item.GetProperty("reservationId").GetInt32() == reservationId);
    }

    [Fact]
    public async Task Occupancy_rule_raises_alert_on_entry_and_resolves_it_on_exit()
    {
        var (operatorClient, facilityId, _) = await CreateOperatorAsync(spots: 2);
        var rule = await operatorClient.PostAsJsonAsync("/api/v1/alert-rules",
            new { parkingFacilityId = facilityId, alertType = "occupancy_high", severity = "high", threshold = 50, enabled = true });
        Assert.Equal(HttpStatusCode.Created, rule.StatusCode);
        Assert.Equal("OCCUPANCY_HIGH", (await rule.ReadJsonAsync()).GetProperty("alertType").GetString());

        var duplicate = await operatorClient.PostAsJsonAsync("/api/v1/alert-rules",
            new { parkingFacilityId = facilityId, alertType = "OCCUPANCY_HIGH", severity = "LOW", threshold = 80, enabled = true });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var (driver, profileId, vehicleId, plate) = await CreateDriverAsync();
        await ReserveAsync(driver, profileId, vehicleId, facilityId);
        Assert.Empty(await AlertsAsync(operatorClient, facilityId));

        // 1 of 2 spots occupied = 50 % -> alert raised automatically after the movement.
        await GateAsync(operatorClient, facilityId, plate, "ENTRY");
        var alert = Assert.Single(await AlertsAsync(operatorClient, facilityId));
        Assert.Equal("OCCUPANCY_HIGH", alert.GetProperty("alertType").GetString());
        Assert.Equal("ACTIVE", alert.GetProperty("status").GetString());
        Assert.Equal(50, alert.GetProperty("contextValue").GetInt32());
        Assert.Contains(await NotificationsAsync(operatorClient),
            item => item.GetProperty("alertId").GetInt32() == alert.GetProperty("id").GetInt32());

        // Evaluating again does not duplicate the active alert.
        var evaluation = await operatorClient.PostAsync($"/api/v1/alerts/evaluation?parkingFacilityId={facilityId}", null);
        Assert.Equal(HttpStatusCode.OK, evaluation.StatusCode);
        Assert.Equal(0, (await evaluation.ReadJsonAsync()).GetProperty("raised").GetInt32());

        await GateAsync(operatorClient, facilityId, plate, "EXIT");
        var resolved = Assert.Single(await AlertsAsync(operatorClient, facilityId));
        Assert.Equal("RESOLVED", resolved.GetProperty("status").GetString());
        Assert.False(string.IsNullOrEmpty(resolved.GetProperty("resolvedAt").GetString()));
    }

    [Fact]
    public async Task Rejected_access_raises_alert_and_other_operators_cannot_evaluate()
    {
        var (operatorClient, facilityId, _) = await CreateOperatorAsync();
        await operatorClient.PostAsJsonAsync("/api/v1/alert-rules",
            new { parkingFacilityId = facilityId, alertType = "ACCESS_REJECTED", severity = "MEDIUM", threshold = 1, enabled = true });
        var (_, _, _, plate) = await CreateDriverAsync();

        var movement = await GateAsync(operatorClient, facilityId, plate, "ENTRY");
        Assert.Equal("REJECTED", movement.GetProperty("status").GetString());
        var alert = Assert.Single(await AlertsAsync(operatorClient, facilityId));
        Assert.Equal("ACCESS_REJECTED", alert.GetProperty("alertType").GetString());
        Assert.Equal(movement.GetProperty("id").GetInt32(), alert.GetProperty("accessMovementId").GetInt32());

        var (otherOperator, _, _) = await CreateOperatorAsync(spots: 1);
        var forbidden = await otherOperator.PostAsync($"/api/v1/alerts/evaluation?parkingFacilityId={facilityId}", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Empty(await AlertsAsync(otherOperator, facilityId));
    }

    [Fact]
    public async Task Long_stay_rule_raises_one_alert_per_stay_and_resolves_it_after_exit()
    {
        var (operatorClient, facilityId, _) = await CreateOperatorAsync();
        await operatorClient.PostAsJsonAsync("/api/v1/alert-rules",
            new { parkingFacilityId = facilityId, alertType = "LONG_STAY", severity = "LOW", threshold = 120, enabled = true });
        var (driver, profileId, vehicleId, plate) = await CreateDriverAsync();
        await ReserveAsync(driver, profileId, vehicleId, facilityId);
        var entry = await GateAsync(operatorClient, facilityId, plate, "ENTRY");
        var stayId = entry.GetProperty("parkingStayId").GetInt32();
        Assert.Empty(await AlertsAsync(operatorClient, facilityId));

        // The vehicle has been inside for three hours.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE parking_stays SET started_at = {0} WHERE id = {1}",
                DateTime.UtcNow.AddHours(-3), stayId);
        }

        for (var run = 0; run < 2; run++)
            Assert.Equal(HttpStatusCode.OK,
                (await operatorClient.PostAsync($"/api/v1/alerts/evaluation?parkingFacilityId={facilityId}", null)).StatusCode);
        var alert = Assert.Single(await AlertsAsync(operatorClient, facilityId));
        Assert.Equal("LONG_STAY", alert.GetProperty("alertType").GetString());
        Assert.Equal(stayId, alert.GetProperty("parkingStayId").GetInt32());
        Assert.True(alert.GetProperty("contextValue").GetInt32() >= 180);

        await GateAsync(operatorClient, facilityId, plate, "EXIT");
        Assert.Equal("RESOLVED", Assert.Single(await AlertsAsync(operatorClient, facilityId)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Operator_admin_cannot_notify_users_outside_their_facilities()
    {
        var (operatorClient, _, _) = await CreateOperatorAsync(spots: 1);
        var stranger = _factory.CreateClient();
        var (strangerId, _) = await stranger.SignUpAndSignInAsync(ApiClientExtensions.UniqueEmail("stranger"), "DRIVER");
        var templates = await (await operatorClient.GetAsync("/api/v1/notification-templates")).ReadJsonAsync();
        var templateId = templates.EnumerateArray().First().GetProperty("id").GetInt32();

        var response = await operatorClient.PostAsJsonAsync("/api/v1/notifications", new
        {
            recipientId = strangerId, notificationTemplateId = templateId, title = "Hola", message = "Spam", channel = "IN_APP"
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Errors_are_returned_in_spanish_or_english_according_to_accept_language()
    {
        using var client = _factory.CreateClient();
        var credentials = new { email = ApiClientExtensions.UniqueEmail("nobody"), password = "Password123!" };

        var english = await client.PostAsJsonAsync("/api/v1/authentication/sign-in", credentials);
        Assert.Equal(HttpStatusCode.Unauthorized, english.StatusCode);
        var englishBody = await english.ReadJsonAsync();
        Assert.Equal("Invalid credentials.", englishBody.GetProperty("detail").GetString());
        Assert.Equal("invalid-credentials", englishBody.GetProperty("code").GetString());

        using var spanishRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/authentication/sign-in")
        {
            Content = JsonContent.Create(credentials)
        };
        spanishRequest.Headers.AcceptLanguage.ParseAdd("es-PE,es;q=0.9,en;q=0.8");
        var spanish = await client.SendAsync(spanishRequest);
        var spanishBody = await spanish.ReadJsonAsync();
        Assert.Equal("Credenciales inválidas.", spanishBody.GetProperty("detail").GetString());
        Assert.Equal("No autenticado", spanishBody.GetProperty("title").GetString());
        Assert.Equal("invalid-credentials", spanishBody.GetProperty("code").GetString());
        Assert.Contains("es", spanish.Content.Headers.ContentLanguage);

        var shortPassword = await client.PostAsJsonAsync("/api/v1/authentication/sign-up?lang=es",
            new { email = ApiClientExtensions.UniqueEmail("short"), password = "123", role = "DRIVER" });
        Assert.Equal(HttpStatusCode.BadRequest, shortPassword.StatusCode);
        Assert.Equal("La contraseña debe tener al menos 8 caracteres.",
            (await shortPassword.ReadJsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Authentication_and_validation_errors_use_localized_problem_details()
    {
        using var client = _factory.CreateClient();
        using var anonymous = new HttpRequestMessage(HttpMethod.Get, "/api/v1/reservations");
        anonymous.Headers.AcceptLanguage.ParseAdd("es");
        var unauthorized = await client.SendAsync(anonymous);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal("application/problem+json", unauthorized.Content.Headers.ContentType?.MediaType);
        var body = await unauthorized.ReadJsonAsync();
        Assert.Equal("unauthenticated", body.GetProperty("code").GetString());
        Assert.StartsWith("Se requiere autenticación", body.GetProperty("detail").GetString());

        using var malformed = new HttpRequestMessage(HttpMethod.Post, "/api/v1/authentication/sign-in")
        {
            Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json")
        };
        malformed.Headers.AcceptLanguage.ParseAdd("es");
        var invalid = await client.SendAsync(malformed);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var invalidBody = await invalid.ReadJsonAsync();
        Assert.Equal("validation-error", invalidBody.GetProperty("code").GetString());
        Assert.Equal("Solicitud inválida", invalidBody.GetProperty("title").GetString());
        Assert.True(invalidBody.TryGetProperty("errors", out _));
    }
}
