#!/usr/bin/env python3
"""
EasyPark - end-to-end check against a running API (local MySQL, never production data).

Creates NEW test users and data, walks the full business flow of every bounded context and
prints one line per check. Phase "verify" re-reads the ids saved by phase "create" to prove that the
data survived an API restart (persistence in MySQL).

Usage:
  python3 scripts/e2e_check.py create  [--base http://localhost:8080]   # flow + saves e2e-state.json
  (restart the API)
  python3 scripts/e2e_check.py verify  [--base http://localhost:8080]   # reads everything again

Only standard library. Exit code 1 when any check fails.
"""
import json
import random
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime, timedelta, timezone

BASE = "http://localhost:8080"
STATE_FILE = "e2e-state.json"
results = []


def call(method, path, body=None, token=None, lang=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(BASE + path, data=data, method=method)
    request.add_header("Content-Type", "application/json")
    if token:
        request.add_header("Authorization", "Bearer " + token)
    if lang:
        request.add_header("Accept-Language", lang)
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            raw = response.read()
            try:
                payload = json.loads(raw) if raw else None
            except ValueError:
                payload = raw.decode(errors="replace")
            return response.status, payload, dict(response.headers)
    except urllib.error.HTTPError as error:
        raw = error.read()
        try:
            payload = json.loads(raw) if raw else None
        except ValueError:
            payload = raw.decode(errors="replace")
        return error.code, payload, dict(error.headers)


def check(name, condition, detail=""):
    results.append((name, bool(condition)))
    print(("PASS " if condition else "FAIL ") + name + ((" | " + str(detail)) if detail and not condition else ""))
    return condition


def sign_up_in(prefix, role):
    email = f"{prefix}.{int(time.time() * 1000)}{random.randint(100, 999)}@e2e.easypark.pe"
    status, body, _ = call("POST", "/api/v1/authentication/sign-up", {"email": email, "password": "Password123!", "role": role})
    check(f"IAM sign-up {role} -> 201", status == 201, body)
    status, body, _ = call("POST", "/api/v1/authentication/sign-in", {"email": email, "password": "Password123!"})
    check(f"IAM sign-in {role} -> 200 + JWT + refresh token", status == 200 and body.get("token") and body.get("refreshToken"), body)
    return email, body["id"], body["token"], body["refreshToken"]


def create_phase():
    status, body, _ = call("GET", "/health/ready")
    check("Health ready (MySQL connected)", status == 200 and body.get("database") == "connected", body)
    status, doc, _ = call("GET", "/openapi/v1.json")
    check("OpenAPI document available (>= 60 operations)", status == 200 and sum(len(v) for v in doc.get("paths", {}).values()) >= 60, status)
    status, _, _ = call("GET", "/scalar/v1")
    check("Scalar page available", status == 200)

    # IAM
    op_email, op_id, op_token, _ = sign_up_in("operator", "OPERATOR_ADMIN")
    dr_email, dr_id, dr_token, dr_refresh = sign_up_in("driver", "DRIVER")
    status, _, _ = call("POST", "/api/v1/authentication/sign-in", {"email": dr_email, "password": "wrong-password"})
    check("IAM wrong password -> 401", status == 401)
    status, body, _ = call("POST", "/api/v1/authentication/sign-up", {"email": dr_email, "password": "Password123!", "role": "DRIVER"})
    check("IAM duplicated e-mail -> 409 email-taken", status == 409 and body.get("code") == "email-taken", body)
    status, body, _ = call("POST", "/api/v1/sessions/refresh", {"refreshToken": dr_refresh})
    check("IAM refresh token rotation -> 200", status == 200, body)
    status, _, _ = call("POST", "/api/v1/sessions/refresh", {"refreshToken": dr_refresh})
    check("IAM refresh token replay -> 401", status == 401)
    status, _, _ = call("GET", "/api/v1/reservations")
    check("Security: anonymous request -> 401", status == 401)

    # Profiles and vehicles
    status, op_profile, _ = call("POST", "/api/v1/profiles", {"firstName": "Opera", "lastName": "E2E", "phone": "+51 900 000 001",
                                                              "companyName": "E2E Parking SAC", "jobTitle": "Admin"}, op_token)
    check("Profiles: operator profile -> 201", status == 201, op_profile)
    status, dr_profile, _ = call("POST", "/api/v1/profiles", {"firstName": "Conduc", "lastName": "E2E", "phone": "+51 900 000 002"}, dr_token)
    check("Profiles: driver profile -> 201", status == 201, dr_profile)
    status, _, _ = call("POST", "/api/v1/profiles", {"firstName": "Dup", "lastName": "E2E", "phone": "+51 900 000 003"}, dr_token)
    check("Profiles: second profile -> 409", status == 409)
    plate = f"E{random.randint(10, 99)}-{random.randint(100, 999)}"
    status, vehicle, _ = call("POST", "/api/v1/vehicles", {"profileId": dr_profile["id"], "plateNumber": plate,
                                                           "vehicleType": "CAR", "isDefault": True}, dr_token)
    check("Vehicles: register vehicle -> 201", status == 201, vehicle)
    status, _, _ = call("POST", "/api/v1/vehicles", {"profileId": dr_profile["id"], "plateNumber": plate, "vehicleType": "CAR"}, dr_token)
    check("Vehicles: duplicated plate -> 409", status == 409)

    # Parking management
    status, facility, _ = call("POST", "/api/v1/parking-facilities", {
        "operatorProfileId": op_profile["id"], "name": "E2E Miraflores", "address": "Av. Larco 123", "latitude": -12.12,
        "longitude": -77.03, "hourlyRate": 6.0, "openTime": "00:00", "closeTime": "23:59", "status": "ACTIVE"}, op_token)
    check("Parking: facility -> 201", status == 201, facility)
    status, _, _ = call("POST", "/api/v1/parking-facilities", {"operatorProfileId": dr_profile["id"], "name": "x", "address": "y",
                                                               "hourlyRate": 1}, dr_token)
    check("Security: driver cannot create facility -> 403", status == 403)
    spots = []
    for code in ("E-01", "E-02"):
        status, spot, _ = call("POST", "/api/v1/parking-spots", {"facilityId": facility["id"], "code": code, "level": 1, "spotType": "CAR"}, op_token)
        check(f"Parking: spot {code} -> 201 AVAILABLE", status == 201 and spot["status"] == "AVAILABLE", spot)
        spots.append(spot)
    status, rule, _ = call("POST", "/api/v1/alert-rules", {"parkingFacilityId": facility["id"], "alertType": "OCCUPANCY_HIGH",
                                                          "severity": "HIGH", "threshold": 50, "enabled": True}, op_token)
    check("Alerts: occupancy rule -> 201", status == 201, rule)

    # Reservations
    start = (datetime.now(timezone.utc) + timedelta(minutes=5)).isoformat()
    status, reservation, _ = call("POST", "/api/v1/reservations", {"driverProfileId": dr_profile["id"], "vehicleId": vehicle["id"],
                                                                   "parkingFacilityId": facility["id"], "startAt": start,
                                                                   "durationMinutes": 60}, dr_token)
    check("Reservations: create -> 201 CONFIRMED (6.00 PEN)", status == 201 and reservation["status"] == "CONFIRMED"
          and float(reservation["estimatedAmount"]) == 6.0, reservation)
    status, body, _ = call("POST", "/api/v1/reservations", {"driverProfileId": dr_profile["id"], "vehicleId": vehicle["id"],
                                                            "parkingSpotId": reservation["parkingSpotId"], "startAt": start,
                                                            "durationMinutes": 30}, dr_token)
    check("Reservations: same spot/time again -> 409", status == 409, body)
    status, spot, _ = call("GET", f"/api/v1/parking-spots/{reservation['parkingSpotId']}", token=op_token)
    check("Parking: reserved spot is RESERVED", spot["status"] == "RESERVED", spot)

    # Access control
    status, entry, _ = call("POST", "/api/v1/access-movements", {"parkingFacilityId": facility["id"], "plateNumber": plate,
                                                                 "movementType": "ENTRY", "registrationMethod": "MANUAL"}, op_token)
    check("Access: entry -> COMPLETED", status == 201 and entry["status"] == "COMPLETED", entry)
    status, again, _ = call("POST", "/api/v1/access-movements", {"parkingFacilityId": facility["id"], "plateNumber": plate,
                                                                 "movementType": "ENTRY"}, op_token)
    check("Access: second entry -> REJECTED", again.get("status") == "REJECTED", again)
    status, alerts, _ = call("GET", f"/api/v1/alerts?parkingFacilityId={facility['id']}&status=ACTIVE", token=op_token)
    check("Alerts: OCCUPANCY_HIGH raised automatically (50%)", any(a["alertType"] == "OCCUPANCY_HIGH" for a in alerts), alerts)
    time.sleep(1.2)
    status, exit_movement, _ = call("POST", "/api/v1/access-movements", {"parkingFacilityId": facility["id"], "plateNumber": plate,
                                                                         "movementType": "EXIT"}, op_token)
    check("Access: exit -> COMPLETED", exit_movement.get("status") == "COMPLETED", exit_movement)
    status, stays, _ = call("GET", f"/api/v1/parking-stays?parkingFacilityId={facility['id']}", token=op_token)
    closed = [s for s in stays if s.get("endedAt")]
    check("Access: stay closed with charged amount", len(closed) == 1 and closed[0].get("chargedAmount") is not None, stays)
    status, spot, _ = call("GET", f"/api/v1/parking-spots/{reservation['parkingSpotId']}", token=op_token)
    check("Parking: spot released -> AVAILABLE", spot["status"] == "AVAILABLE", spot)
    status, r, _ = call("GET", f"/api/v1/reservations/{reservation['id']}", token=dr_token)
    check("Reservations: COMPLETED after exit", r["status"] == "COMPLETED", r)
    status, alerts, _ = call("GET", f"/api/v1/alerts?parkingFacilityId={facility['id']}", token=op_token)
    check("Alerts: occupancy alert auto-resolved after exit", all(a["status"] == "RESOLVED" for a in alerts) and alerts, alerts)

    # Notifications
    status, notes, _ = call("GET", "/api/v1/notifications", token=dr_token)
    types = {n["title"] for n in notes}
    check("Notifications: reservation, check-in and check-out for the driver", len(notes) >= 3, types)
    status, op_notes, _ = call("GET", "/api/v1/notifications", token=op_token)
    check("Notifications: alert notification for the operator", any(n.get("alertId") for n in op_notes), op_notes)
    status, _, _ = call("PUT", f"/api/v1/notifications/{notes[0]['id']}", {"status": "READ"}, dr_token)
    check("Notifications: mark as READ -> 200", status == 200)
    status, _, _ = call("GET", f"/api/v1/notifications/{notes[0]['id']}", token=op_token)
    check("Security: other account cannot read the notification -> 404", status == 404)

    # Analytics and reporting
    status, metric, _ = call("POST", "/api/v1/occupancy-metrics", {"parkingFacilityId": facility["id"]}, op_token)
    check("Analytics: occupancy snapshot from MySQL", status == 201 and metric["totalSpots"] == 2 and metric["entryCount"] >= 1, metric)
    now = datetime.now(timezone.utc)
    status, report, _ = call("POST", "/api/v1/reports", {"parkingFacilityId": facility["id"], "reportType": "OCCUPANCY",
                                                         "periodStart": (now - timedelta(hours=1)).isoformat(),
                                                         "periodEnd": (now + timedelta(minutes=1)).isoformat()}, op_token)
    check("Analytics: report with real movements and revenue", status == 201 and report["totalMovements"] >= 3
          and report["completedStays"] == 1, report)
    status, _, _ = call("GET", "/api/v1/reports", token=dr_token)
    check("Security: driver cannot read reports -> 403", status == 403)

    # Second operator isolation
    _, _, op2_token, _ = sign_up_in("operator2", "OPERATOR_ADMIN")
    call("POST", "/api/v1/profiles", {"firstName": "Otro", "lastName": "E2E", "phone": "+51 900 000 009", "companyName": "Otra SAC"}, op2_token)
    status, _, _ = call("PUT", f"/api/v1/parking-spots/{spots[0]['id']}", {"status": "OUT_OF_SERVICE"}, op2_token)
    check("Security: another operator cannot modify the spot -> 403", status == 403)
    status, _, _ = call("GET", f"/api/v1/reports/{report['id']}", token=op2_token)
    check("Security: another operator cannot read the report -> 403", status == 403)

    # Languages
    status, body, headers = call("POST", "/api/v1/authentication/sign-in", {"email": "nobody@e2e.pe", "password": "x"}, lang="es")
    check("i18n: Spanish error message", body.get("detail") == "Credenciales inválidas." and headers.get("Content-Language") == "es", body)
    status, body, _ = call("POST", "/api/v1/authentication/sign-in", {"email": "nobody@e2e.pe", "password": "x"}, lang="en")
    check("i18n: English error message", body.get("detail") == "Invalid credentials.", body)

    state = {"operator": {"email": op_email, "id": op_id}, "driver": {"email": dr_email, "id": dr_id},
             "facilityId": facility["id"], "spotIds": [s["id"] for s in spots], "reservationId": reservation["id"],
             "vehicleId": vehicle["id"], "reportId": report["id"], "plate": plate}
    with open(STATE_FILE, "w", encoding="utf-8") as handle:
        json.dump(state, handle, indent=2)
    print(f"State saved to {STATE_FILE}")


def verify_phase():
    with open(STATE_FILE, encoding="utf-8") as handle:
        state = json.load(handle)
    _, body, _ = call("POST", "/api/v1/authentication/sign-in", {"email": state["operator"]["email"], "password": "Password123!"})
    op_token = body.get("token") if isinstance(body, dict) else None
    check("Persistence: operator can sign in after restart", op_token, body)
    _, body, _ = call("POST", "/api/v1/authentication/sign-in", {"email": state["driver"]["email"], "password": "Password123!"})
    dr_token = body.get("token") if isinstance(body, dict) else None
    check("Persistence: driver can sign in after restart", dr_token, body)
    status, facility, _ = call("GET", f"/api/v1/parking-facilities/{state['facilityId']}", token=op_token)
    check("Persistence: facility and spots kept", status == 200 and facility["totalSpots"] == 2, facility)
    status, reservation, _ = call("GET", f"/api/v1/reservations/{state['reservationId']}", token=dr_token)
    check("Persistence: reservation kept as COMPLETED", status == 200 and reservation["status"] == "COMPLETED", reservation)
    status, vehicle, _ = call("GET", f"/api/v1/vehicles/{state['vehicleId']}", token=dr_token)
    check("Persistence: vehicle kept", status == 200 and vehicle["plateNumber"] == state["plate"], vehicle)
    status, movements, _ = call("GET", f"/api/v1/access-movements?parkingFacilityId={state['facilityId']}", token=op_token)
    check("Persistence: access movements kept (entry, rejected entry, exit)", status == 200 and len(movements) == 3, movements)
    status, report, _ = call("GET", f"/api/v1/reports/{state['reportId']}", token=op_token)
    check("Persistence: report kept", status == 200 and report["completedStays"] == 1, report)
    status, notes, _ = call("GET", "/api/v1/notifications", token=dr_token)
    check("Persistence: notifications kept (one READ)", status == 200 and any(n["status"] == "READ" for n in notes), notes)
    status, alerts, _ = call("GET", f"/api/v1/alerts?parkingFacilityId={state['facilityId']}", token=op_token)
    check("Persistence: alerts kept", status == 200 and len(alerts) >= 1, alerts)


if __name__ == "__main__":
    args = sys.argv[1:]
    if "--base" in args:
        BASE = args[args.index("--base") + 1].rstrip("/")
    if not BASE.startswith(("http://localhost", "http://127.0.0.1")) and "--allow-remote" not in args:
        sys.exit("Refusing to create test data outside localhost (use --allow-remote on purpose).")
    phase = args[0] if args and not args[0].startswith("--") else "create"
    create_phase() if phase == "create" else verify_phase()
    failed = [name for name, ok in results if not ok]
    print(f"\n{len(results) - len(failed)}/{len(results)} checks passed")
    sys.exit(1 if failed else 0)
