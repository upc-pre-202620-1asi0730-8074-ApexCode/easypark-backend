using System.Text.RegularExpressions;

namespace EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Localization;

/// <summary>
///     Language support of the API (English and Spanish). The domain always raises its messages in English with a
///     stable <c>code</c>; this class translates them to the language requested by the client through the
///     <c>Accept-Language</c> header (or the <c>lang</c> query parameter). English is the default.
///     The mechanism does not depend on ICU cultures, so it works with <c>InvariantGlobalization</c>.
/// </summary>
public static class ApiLocalizer
{
    public const string English = "en";
    public const string Spanish = "es";
    public static readonly IReadOnlyList<string> SupportedLanguages = new[] { English, Spanish };

    private const string LanguageItemKey = "EasyPark.Language";

    /// <summary>Resolves and caches the language of the current request ("en" or "es").</summary>
    public static string GetLanguage(this HttpContext context)
    {
        if (context.Items.TryGetValue(LanguageItemKey, out var cached) && cached is string language) return language;
        language = ResolveLanguage(context.Request.Query["lang"].ToString(),
            context.Request.Headers.AcceptLanguage.ToString());
        context.Items[LanguageItemKey] = language;
        return language;
    }

    /// <summary>
    ///     Picks the best supported language: the <c>lang</c> query value first, then the Accept-Language entries
    ///     ordered by their quality value. Unsupported or empty values fall back to English.
    /// </summary>
    public static string ResolveLanguage(string? queryValue, string? acceptLanguage)
    {
        var fromQuery = Normalize(queryValue);
        if (fromQuery is not null) return fromQuery;
        if (string.IsNullOrWhiteSpace(acceptLanguage)) return English;

        var candidates = acceptLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select((entry, index) =>
            {
                var parts = entry.Split(';', StringSplitOptions.TrimEntries);
                var quality = 1.0;
                foreach (var parameter in parts.Skip(1))
                    if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                        double.TryParse(parameter[2..], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                        quality = parsed;
                return (Language: Normalize(parts[0]), Quality: quality, Index: index);
            })
            .Where(candidate => candidate.Language is not null && candidate.Quality > 0)
            .OrderByDescending(candidate => candidate.Quality)
            .ThenBy(candidate => candidate.Index);
        return candidates.Select(candidate => candidate.Language).FirstOrDefault() ?? English;
    }

    /// <summary>Translates an English API message to the requested language (unknown messages are kept).</summary>
    public static string Translate(string message, string language)
    {
        if (language != Spanish || string.IsNullOrEmpty(message)) return message;
        if (SpanishMessages.TryGetValue(message, out var exact)) return exact;
        foreach (var (pattern, replacement) in SpanishPatterns)
        {
            var match = pattern.Match(message);
            if (match.Success) return pattern.Replace(message, replacement);
        }

        return message;
    }

    /// <summary>Title of an error response for an HTTP status code.</summary>
    public static string Title(int statusCode, string language)
    {
        return (statusCode, language == Spanish) switch
        {
            (400, false) => "Bad Request",
            (400, true) => "Solicitud inválida",
            (401, false) => "Unauthorized",
            (401, true) => "No autenticado",
            (403, false) => "Forbidden",
            (403, true) => "Acceso denegado",
            (404, false) => "Not Found",
            (404, true) => "No encontrado",
            (409, false) => "Conflict",
            (409, true) => "Conflicto",
            (422, false) => "Unprocessable Entity",
            (422, true) => "Regla de negocio no cumplida",
            (_, false) => "Internal Server Error",
            (_, true) => "Error interno del servidor"
        };
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var primary = value.Trim().Split('-', '_')[0].ToLowerInvariant();
        return SupportedLanguages.Contains(primary) ? primary : null;
    }

    private static readonly Dictionary<string, string> SpanishMessages = new(StringComparer.Ordinal)
    {
        // Generic / infrastructure
        ["The resource was modified by another operation. Reload the data and try again."] =
            "El recurso fue modificado por otra operación. Vuelve a cargar los datos e inténtalo nuevamente.",
        ["A record with the same unique value already exists."] = "Ya existe un registro con el mismo valor único.",
        ["The request could not be completed. Check the server logs using the traceId."] =
            "No se pudo completar la solicitud. Revisa los registros del servidor con el traceId.",
        ["One or more validation errors occurred."] = "Se produjeron uno o más errores de validación.",
        ["Authentication is required. Send a valid Bearer token."] =
            "Se requiere autenticación. Envía un token Bearer válido.",
        ["You do not have permission to perform this operation."] =
            "No tienes permiso para realizar esta operación.",
        ["Password updated."] = "Contraseña actualizada.",

        // IAM and sessions
        ["Invalid credentials."] = "Credenciales inválidas.",
        ["The account is not active."] = "La cuenta no está activa.",
        ["The e-mail address is already registered."] = "El correo electrónico ya está registrado.",
        ["A valid e-mail address is required."] = "Se requiere un correo electrónico válido.",
        ["The current password is incorrect."] = "La contraseña actual es incorrecta.",
        ["Self-registration is only available for the DRIVER and OPERATOR_ADMIN roles."] =
            "El registro solo está disponible para los roles DRIVER y OPERATOR_ADMIN.",
        ["The access token does not identify a user account."] = "El token de acceso no identifica una cuenta de usuario.",
        ["The account associated with this session no longer exists."] = "La cuenta asociada a esta sesión ya no existe.",
        ["Account is no longer active."] = "La cuenta ya no está activa.",
        ["Invalid refresh token."] = "Token de renovación inválido.",
        ["Refresh token is expired or revoked."] = "El token de renovación venció o fue revocado.",
        ["Refresh token required."] = "Se requiere el token de renovación.",
        ["Refresh token was already used."] = "El token de renovación ya fue utilizado.",
        ["Active session not found."] = "No se encontró la sesión activa.",

        // Profiles and vehicles
        ["A profile already exists for this user account."] = "Ya existe un perfil para esta cuenta de usuario.",
        ["Profile not found."] = "Perfil no encontrado.",
        ["A user can only create their own profile."] = "Un usuario solo puede crear su propio perfil.",
        ["A user can only read their own profile."] = "Un usuario solo puede consultar su propio perfil.",
        ["A user can only update their own profile."] = "Un usuario solo puede actualizar su propio perfil.",
        ["Create your profile before registering vehicles."] = "Crea tu perfil antes de registrar vehículos.",
        ["Create your profile before booking a parking spot."] = "Crea tu perfil antes de reservar un espacio.",
        ["Vehicle not found."] = "Vehículo no encontrado.",
        ["The vehicle belongs to another driver."] = "El vehículo pertenece a otro conductor.",
        ["The vehicle is already registered on your profile."] = "El vehículo ya está registrado en tu perfil.",
        ["The plate number is already registered."] = "La placa ya está registrada.",
        ["The plate number is already registered by another driver."] = "La placa ya está registrada por otro conductor.",
        ["The plate number must look like ABC-123 (car) or 1234-AB (motorcycle)."] =
            "La placa debe tener el formato ABC-123 (auto) o 1234-AB (moto).",
        ["The plate number of a vehicle cannot be changed. Register a new vehicle instead."] =
            "La placa de un vehículo no se puede cambiar. Registra un vehículo nuevo.",
        ["A driver can only assign vehicles to their own profile."] = "Un conductor solo puede asignar vehículos a su propio perfil.",
        ["A driver can only list the vehicles of their own profile."] = "Un conductor solo puede listar los vehículos de su propio perfil.",
        ["A driver can only register vehicles on their own profile."] = "Un conductor solo puede registrar vehículos en su propio perfil.",
        ["Assign the vehicle to your profile to claim it."] = "Asigna el vehículo a tu perfil para reclamarlo.",
        ["Only the driver can update their vehicles."] = "Solo el conductor puede actualizar sus vehículos.",
        ["Operators can only register vehicles without owner."] = "Los operadores solo pueden registrar vehículos sin propietario.",
        ["Only an owned vehicle can be the default one."] = "Solo un vehículo con propietario puede ser el predeterminado.",
        ["The field 'plateNumber' is required."] = "El campo 'plateNumber' es obligatorio.",

        // Parking management
        ["Parking facility not found."] = "Estacionamiento no encontrado.",
        ["Parking spot not found."] = "Espacio de estacionamiento no encontrado.",
        ["The parking facility belongs to another operator."] = "El estacionamiento pertenece a otro operador.",
        ["The parking facility is not accepting reservations."] = "El estacionamiento no está aceptando reservas.",
        ["An operator can only list their own facilities."] = "Un operador solo puede listar sus propios estacionamientos.",
        ["operatorProfileId must be the profile of the authenticated operator."] =
            "operatorProfileId debe ser el perfil del operador autenticado.",
        ["Create your operator profile before managing parking facilities."] =
            "Crea tu perfil de operador antes de gestionar estacionamientos.",
        ["Create your operator profile before managing parking spots."] =
            "Crea tu perfil de operador antes de gestionar espacios.",
        ["Opening and closing times must use the HH:mm format."] = "Los horarios de apertura y cierre deben usar el formato HH:mm.",
        ["The field 'hourlyRate' is required."] = "El campo 'hourlyRate' es obligatorio.",
        ["The hourly rate must be between 0 and 1000."] = "La tarifa por hora debe estar entre 0 y 1000.",
        ["The latitude must be between -90 and 90."] = "La latitud debe estar entre -90 y 90.",
        ["The longitude must be between -180 and 180."] = "La longitud debe estar entre -180 y 180.",
        ["The level must be between -10 and 100."] = "El nivel debe estar entre -10 y 100.",
        ["The field 'facilityId' is required."] = "El campo 'facilityId' es obligatorio.",
        ["A spot becomes RESERVED only through a reservation."] = "Un espacio pasa a RESERVED solo mediante una reserva.",
        ["Only an out-of-service spot can return to service."] = "Solo un espacio fuera de servicio puede volver a servicio.",
        ["The spot has a vehicle registered by access control. Register its exit first."] =
            "El espacio tiene un vehículo registrado por control de acceso. Registra primero su salida.",
        ["The spot is held by a confirmed reservation. The reservation must be cancelled first."] =
            "El espacio está retenido por una reserva confirmada. Primero se debe cancelar la reserva.",

        // Reservations
        ["Reservation not found."] = "Reserva no encontrada.",
        ["The field 'vehicleId' is required."] = "El campo 'vehicleId' es obligatorio.",
        ["The field 'startAt' is required."] = "El campo 'startAt' es obligatorio.",
        ["The field 'durationMinutes' is required."] = "El campo 'durationMinutes' es obligatorio.",
        ["The reservation cannot start in the past."] = "La reserva no puede iniciar en el pasado.",
        ["The selected vehicle is not registered on your profile."] = "El vehículo seleccionado no está registrado en tu perfil.",
        ["The selected spot is not available."] = "El espacio seleccionado no está disponible.",
        ["There are no available spots for this vehicle type in the facility."] =
            "No hay espacios disponibles para este tipo de vehículo en el estacionamiento.",
        ["The vehicle already has a reservation that overlaps this time range."] =
            "El vehículo ya tiene una reserva que se superpone con este horario.",
        ["The spot does not belong to the facility."] = "El espacio no pertenece al estacionamiento.",
        ["Provide parkingFacilityId or parkingSpotId."] = "Indica parkingFacilityId o parkingSpotId.",
        ["A driver can only reserve with their own profile."] = "Un conductor solo puede reservar con su propio perfil.",
        ["A driver can only manage their own reservations."] = "Un conductor solo puede gestionar sus propias reservas.",
        ["A driver can only read their own reservations."] = "Un conductor solo puede consultar sus propias reservas.",
        ["The reservation belongs to another operator's facility."] = "La reserva pertenece al estacionamiento de otro operador.",
        ["You cannot manage this reservation."] = "No puedes gestionar esta reserva.",
        ["Only cancellation can be requested; the other status changes are made by the platform."] =
            "Solo se puede solicitar la cancelación; los demás cambios de estado los realiza la plataforma.",

        // Access control
        ["Access movement not found."] = "Movimiento de acceso no encontrado.",
        ["Parking stay not found."] = "Permanencia no encontrada.",
        ["Create your operator profile before using access control."] =
            "Crea tu perfil de operador antes de usar el control de acceso.",
        ["The field 'parkingFacilityId' is required."] = "El campo 'parkingFacilityId' es obligatorio.",
        ["The field 'parkingSpotId' is required."] = "El campo 'parkingSpotId' es obligatorio.",
        ["The new spot must be AVAILABLE and in the same facility."] =
            "El nuevo espacio debe estar AVAILABLE y en el mismo estacionamiento.",
        ["A closed parking stay cannot be reassigned."] = "Una permanencia cerrada no se puede reasignar.",
        ["The parking stay is already closed."] = "La permanencia ya está cerrada.",
        ["Only a movement under review can be rejected."] = "Solo se puede rechazar un movimiento en revisión.",
        ["A movement under review can only be closed with status REJECTED."] =
            "Un movimiento en revisión solo se puede cerrar con el estado REJECTED.",

        // Monitoring, notifications and analytics
        ["You do not manage this facility."] = "No administras este estacionamiento.",
        ["Allowed values: ACTIVE or RESOLVED."] = "Valores permitidos: ACTIVE o RESOLVED.",
        ["A resolved alert cannot be reopened."] = "Una alerta resuelta no se puede reabrir.",
        ["Note is too long."] = "La nota es demasiado larga.",
        ["Stay does not belong to the facility."] = "La permanencia no pertenece al estacionamiento.",
        ["Movement does not belong to the facility."] = "El movimiento no pertenece al estacionamiento.",
        ["Threshold cannot be negative."] = "El umbral no puede ser negativo.",
        ["The occupancy threshold is a percentage between 0 and 100."] = "El umbral de ocupación es un porcentaje entre 0 y 100.",
        ["The facility already has a rule of this type."] = "El estacionamiento ya tiene una regla de este tipo.",
        ["Cannot transfer an alert rule to another facility."] = "No se puede trasladar una regla de alerta a otro estacionamiento.",
        ["Cannot transfer a metric to another facility."] = "No se puede trasladar una métrica a otro estacionamiento.",
        ["Cannot transfer reports between facilities."] = "No se pueden trasladar reportes entre estacionamientos.",
        ["Period must be ordered and no longer than 366 days."] =
            "El periodo debe estar ordenado y no superar los 366 días.",
        ["Allowed values: SENT or READ."] = "Valores permitidos: SENT o READ.",
        ["A read notification cannot return to SENT."] = "Una notificación leída no puede volver a SENT.",
        ["Cannot inspect another account's notifications."] = "No puedes consultar las notificaciones de otra cuenta.",
        ["Recipient does not exist."] = "El destinatario no existe.",
        ["Template does not exist."] = "La plantilla no existe.",
        ["You can only notify drivers with reservations in your facilities."] =
            "Solo puedes notificar a conductores con reservas en tus estacionamientos.",
        ["The reservation does not belong to your facilities."] = "La reserva no pertenece a tus estacionamientos.",
        ["The parking stay does not belong to your facilities."] = "La permanencia no pertenece a tus estacionamientos.",
        ["The alert does not belong to your facilities."] = "La alerta no pertenece a tus estacionamientos."
    };

    private static readonly (Regex Pattern, string Replacement)[] SpanishPatterns =
    {
        (new Regex(@"^The field '(?<f>[^']+)' is required\.$"), "El campo '${f}' es obligatorio."),
        (new Regex(@"^The field '(?<f>[^']+)' cannot exceed (?<n>\d+) characters\.$"),
            "El campo '${f}' no puede superar ${n} caracteres."),
        (new Regex(@"^The field '(?<f>[^']+)' must be one of: (?<v>.+)\.$"), "El campo '${f}' debe ser uno de: ${v}."),
        (new Regex(@"^The password must contain at least (?<n>\d+) characters\.$"),
            "La contraseña debe tener al menos ${n} caracteres."),
        (new Regex(@"^The password cannot exceed (?<n>\d+) characters\.$"), "La contraseña no puede superar ${n} caracteres."),
        (new Regex(@"^The duration must be between (?<a>\d+) and (?<b>\d+) minutes\.$"),
            "La duración debe estar entre ${a} y ${b} minutos."),
        (new Regex(@"^The code (?<c>.+) already exists in this facility\.$"),
            "El código ${c} ya existe en este estacionamiento."),
        (new Regex(@"^The spot (?<c>.+) is not available\.$"), "El espacio ${c} no está disponible."),
        (new Regex(@"^The spot (?<c>.+) cannot be occupied\.$"), "El espacio ${c} no se puede ocupar."),
        (new Regex(@"^The spot accepts (?<a>\S+) vehicles and the selected vehicle is (?<b>\S+)\.$"),
            "El espacio acepta vehículos ${a} y el vehículo seleccionado es ${b}."),
        (new Regex(@"^A (?<s>\S+) reservation cannot be cancelled\.$"), "Una reserva ${s} no se puede cancelar."),
        (new Regex(@"^A (?<s>\S+) reservation cannot be completed\.$"), "Una reserva ${s} no se puede completar."),
        (new Regex(@"^A (?<s>\S+) reservation cannot become ACTIVE\.$"), "Una reserva ${s} no puede pasar a ACTIVE."),
        (new Regex(@"^A (?<s>\S+) reservation cannot expire\.$"), "Una reserva ${s} no puede vencer."),
        (new Regex(@"^The (?<f>.+) field is required\.$"), "El campo ${f} es obligatorio."),
        (new Regex(@"^The value is not valid\.$"), "El valor no es válido."),
        (new Regex(@"^The JSON value could not be converted to (?<t>.+?)\..*$"),
            "El valor JSON no se pudo convertir al tipo ${t}."),
        (new Regex(@"^(?<r>.+) was not found\.$"), "No se encontró el recurso solicitado (${r})."),
        (new Regex(@"^(?<f>[a-z-]+) is required and must not exceed (?<n>\d+) characters\.$"),
            "El campo ${f} es obligatorio y no puede superar ${n} caracteres.")
    };
}
