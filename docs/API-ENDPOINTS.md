# EasyPark REST — 61 operaciones HTTP

Generado desde `/openapi/v1.json` (Sprint 4). Todas las rutas están bajo `/api/v1`; las rutas de salud, Scalar y Swagger no cuentan.
Documentación interactiva: `/scalar/v1` (principal) y `/swagger`. Cada operación documenta parámetros, cuerpo, códigos de respuesta (200/201/204, 400, 401, 403, 404, 409, 422, 500) y el encabezado opcional `Accept-Language`.

| # | Bounded context | Método | Ruta | JWT | Descripción |
|---:|---|---|---|---|---|
| 1 | IAM | `PUT` | `/api/v1/authentication/password` | Sí | Changes the password of the authenticated account. Returns 200, 400, 401 or 422 (wrong current password). |
| 2 | IAM | `POST` | `/api/v1/authentication/sign-in` | No | Validates the credentials and returns a JWT. Returns 200, 401 (invalid credentials) or 403 (inactive). |
| 3 | IAM | `POST` | `/api/v1/authentication/sign-up` | No | Registers a DRIVER or OPERATOR_ADMIN account. Returns 201, 400 (invalid data) or 409 (e-mail taken). |
| 4 | IAM Sessions | `GET` | `/api/v1/sessions` | Sí | Lists the active sessions (refresh tokens) of the authenticated account, without the token value. |
| 5 | IAM Sessions | `POST` | `/api/v1/sessions` | Sí | Issues a refresh token for the authenticated account (shown only once). |
| 6 | IAM Sessions | `POST` | `/api/v1/sessions/refresh` | No | Exchanges a refresh token for a new access token and a new refresh token (rotation; a reused token is rejected with 401). |
| 7 | IAM Sessions | `POST` | `/api/v1/sessions/revoke` | Sí | Revokes one refresh token of the authenticated account (sign-out). Returns 204. |
| 8 | IAM Sessions | `DELETE` | `/api/v1/sessions/{id}` | Sí | Revokes a session of the authenticated account by id. Returns 204. |
| 9 | Profiles and Vehicles | `GET` | `/api/v1/profiles` | Sí | Returns a list with the profile of the authenticated user (empty when it has not been created yet). `userAccountId`, when present, must be the authenticated user. |
| 10 | Profiles and Vehicles | `POST` | `/api/v1/profiles` | Sí | Creates the profile of the authenticated user. 409 `profile-exists` when it already has one. |
| 11 | Profiles and Vehicles | `GET` | `/api/v1/profiles/{id}` | Sí | Returns the profile when it belongs to the authenticated user (404 otherwise). |
| 12 | Profiles and Vehicles | `PUT` | `/api/v1/profiles/{id}` | Sí | Updates the profile of the authenticated user. |
| 13 | Profiles and Vehicles | `GET` | `/api/v1/vehicles` | Sí | Driver: `profileId` (own profile) or `plateNumber`. A plate owned by another driver is not disclosed (empty list). Operator: `plateNumber` lookup. |
| 14 | Profiles and Vehicles | `POST` | `/api/v1/vehicles` | Sí | Registers a vehicle. Returns 201, 400 (invalid plate/type) or 409 (plate already registered). |
| 15 | Profiles and Vehicles | `GET` | `/api/v1/vehicles/{id}` | Sí | Returns a vehicle. Drivers only see their own vehicles; operators can see any vehicle. |
| 16 | Profiles and Vehicles | `PUT` | `/api/v1/vehicles/{id}` | Sí | Updates type, brand, model, color or default flag of a vehicle of the driver. The plate cannot change. |
| 17 | Parking Management | `GET` | `/api/v1/parking-facilities` | Sí | Operators: their facilities. Drivers: ACTIVE facilities. Optional filters: `q` (name/address), `maxHourlyRate`, `onlyAvailable=true`, and `latitude`+`longitude` to sort by distance. |
| 18 | Parking Management | `POST` | `/api/v1/parking-facilities` | Sí | Creates a facility for the authenticated operator (name, address, location, hourly rate in PEN, opening hours). |
| 19 | Parking Management | `GET` | `/api/v1/parking-facilities/{id}` | Sí | Returns a facility with its availability. Drivers only see ACTIVE facilities; operators only their own. |
| 20 | Parking Management | `PUT` | `/api/v1/parking-facilities/{id}` | Sí | Updates a facility of the authenticated operator, including its status (ACTIVE/INACTIVE). |
| 21 | Parking Management | `GET` | `/api/v1/parking-spots` | Sí | Lists the spots visible to the user (operators: their facilities; drivers: active facilities) with their current status. Optional `facilityId` filter. |
| 22 | Parking Management | `POST` | `/api/v1/parking-spots` | Sí | Creates a spot in a facility of the operator. 409 `code-taken` when the code already exists in the facility. |
| 23 | Parking Management | `GET` | `/api/v1/parking-spots/{id}` | Sí | Returns one spot with its status (AVAILABLE, RESERVED, OCCUPIED, OUT_OF_SERVICE). |
| 24 | Parking Management | `PUT` | `/api/v1/parking-spots/{id}` | Sí | Updates code, level, type or status. RESERVED is set only by reservations; a spot in use cannot be freed or taken out of service (409 `spot-in-use`). |
| 25 | Reservations | `GET` | `/api/v1/reservations` | Sí | Drivers: their reservations. Operators: reservations of their facilities. |
| 26 | Reservations | `POST` | `/api/v1/reservations` | Sí | Creates a CONFIRMED reservation and reserves the spot. 409 `no-availability` when there is no spot. |
| 27 | Reservations | `GET` | `/api/v1/reservations/{id}` | Sí | Returns a reservation of the driver, or of the operator's facilities. |
| 28 | Reservations | `PUT` | `/api/v1/reservations/{id}` | Sí | Cancels the reservation when `status` is CANCELLED and frees the spot. Sending the current status again is accepted (idempotent); any other change returns 409. |
| 29 | Reservations | `POST` | `/api/v1/reservations/{id}/cancellation` | Sí | Explicit cancellation endpoint (equivalent to PUT with status CANCELLED). |
| 30 | Access Control | `GET` | `/api/v1/access-movements` | Sí | Lists the entries and exits of the operator's facilities (optionally of one facility), newest first. |
| 31 | Access Control | `POST` | `/api/v1/access-movements` | Sí | Registers an entry or exit by plate. Always returns 201 with the stored movement; check `status`: COMPLETED (allowed), REJECTED or UNDER_REVIEW (see `note`). |
| 32 | Access Control | `GET` | `/api/v1/access-movements/{id}` | Sí | Returns one movement of the operator's facilities. 404 when it does not exist or belongs to another operator. |
| 33 | Access Control | `PUT` | `/api/v1/access-movements/{id}` | Sí | Closes a movement UNDER_REVIEW with status REJECTED. |
| 34 | Access Control | `GET` | `/api/v1/parking-stays` | Sí | Lists the parking stays of the operator's facilities. `open=true` returns only vehicles still inside. |
| 35 | Access Control | `GET` | `/api/v1/parking-stays/{id}` | Sí | Returns one parking stay of the operator's facilities (entry, exit, spot and charged amount). |
| 36 | Access Control | `PUT` | `/api/v1/parking-stays/{id}` | Sí | Reassigns an open stay to another AVAILABLE spot of the same facility. |
| 37 | Monitoring and Alerts | `GET` | `/api/v1/alert-rules` | Sí | Lists the rules of the operator's facilities (optionally of one facility). |
| 38 | Monitoring and Alerts | `POST` | `/api/v1/alert-rules` | Sí | Creates a rule. 409 when the facility already has a rule of the same type. |
| 39 | Monitoring and Alerts | `GET` | `/api/v1/alert-rules/{id}` | Sí | Returns one rule. 403 when it belongs to another operator's facility. |
| 40 | Monitoring and Alerts | `PUT` | `/api/v1/alert-rules/{id}` | Sí | Updates the type, severity, threshold or enabled flag. The facility cannot change. |
| 41 | Monitoring and Alerts | `GET` | `/api/v1/alerts` | Sí | Lists alerts, newest first. Optional filters: `parkingFacilityId` and `status` (ACTIVE/RESOLVED). |
| 42 | Monitoring and Alerts | `POST` | `/api/v1/alerts` | Sí | Registers a manual alert. The stay and movement, when given, must belong to the facility. |
| 43 | Monitoring and Alerts | `POST` | `/api/v1/alerts/evaluation` | Sí | Evaluates the enabled rules of a facility now (the platform also does it periodically) and returns how many alerts were raised and resolved. |
| 44 | Monitoring and Alerts | `GET` | `/api/v1/alerts/{id}` | Sí | Returns one alert of the operator's facilities. |
| 45 | Monitoring and Alerts | `PUT` | `/api/v1/alerts/{id}` | Sí | Resolves an alert (status RESOLVED) or updates its note. 409 when reopening a resolved alert. |
| 46 | Notifications | `GET` | `/api/v1/notification-templates` | Sí | Lists the notification templates (type + locale es/en) used by the automatic notifications. |
| 47 | Notifications | `POST` | `/api/v1/notification-templates` | Sí | Creates a template (OPERATOR_ADMIN). 409 when the type/locale pair already exists. |
| 48 | Notifications | `GET` | `/api/v1/notification-templates/{id}` | Sí | Returns one notification template. |
| 49 | Notifications | `PUT` | `/api/v1/notification-templates/{id}` | Sí | Updates a template (OPERATOR_ADMIN). 409 when the type/locale pair already exists. |
| 50 | Notifications | `GET` | `/api/v1/notifications` | Sí | Lists the notifications of the authenticated account, newest first. Optional `status` filter. |
| 51 | Notifications | `POST` | `/api/v1/notifications` | Sí | Sends a manual notification. The recipient must be the administrator or a driver with a reservation in one of the administrator's facilities; the referenced reservation, stay and alert must also belong to those facilities. |
| 52 | Notifications | `GET` | `/api/v1/notifications/{id}` | Sí | Returns one notification of the authenticated account (404 for other accounts). |
| 53 | Notifications | `PUT` | `/api/v1/notifications/{id}` | Sí | Marks a notification of the authenticated account as READ (or keeps it SENT). |
| 54 | Analytics and Reporting | `GET` | `/api/v1/occupancy-metrics` | Sí | Lists the occupancy snapshots of the operator's facilities, newest first. |
| 55 | Analytics and Reporting | `POST` | `/api/v1/occupancy-metrics` | Sí | Takes a snapshot calculated from the real MySQL data: spots by status, occupancy %, entries/exits, average stay and revenue of the last hour. |
| 56 | Analytics and Reporting | `GET` | `/api/v1/occupancy-metrics/{id}` | Sí | Returns one occupancy snapshot. |
| 57 | Analytics and Reporting | `PUT` | `/api/v1/occupancy-metrics/{id}` | Sí | Recalculates an existing snapshot from the current data. |
| 58 | Analytics and Reporting | `GET` | `/api/v1/reports` | Sí | Lists the reports of the operator's facilities, newest first. |
| 59 | Analytics and Reporting | `POST` | `/api/v1/reports` | Sí | Generates a report for a period (max. 366 days) from the real movements and closed stays: total movements, completed stays and revenue. |
| 60 | Analytics and Reporting | `GET` | `/api/v1/reports/{id}` | Sí | Returns one report. |
| 61 | Analytics and Reporting | `PUT` | `/api/v1/reports/{id}` | Sí | Changes the type or period of a report and recalculates it. |
