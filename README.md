# EasyPark Platform — Backend (ASP.NET Core 10 + MySQL)

Servicios RESTful de **EasyPark**, plataforma para buscar, reservar y controlar el acceso a estacionamientos.
Monolito modular con Domain-Driven Design: cada *bounded context* tiene capas `Domain`, `Application`,
`Infrastructure` e `Interfaces` y se comunica con los demás mediante fachadas ACL.

| Bounded context | Responsabilidad | Recursos |
|---|---|---|
| IAM | Registro, inicio de sesión, cambio de contraseña, JWT y refresh tokens rotativos | `authentication`, `sessions` |
| Profiles and Vehicles | Perfil del conductor u operador, vehículos y propiedad de placas | `profiles`, `vehicles` |
| Parking Management | Estacionamientos, espacios, tarifas y disponibilidad | `parking-facilities`, `parking-spots` |
| Reservations | Reserva, cancelación y vencimiento automático; evita reservas incompatibles del mismo espacio | `reservations` |
| Access Control | Ingresos, salidas, permanencias, cálculo de tarifa y liberación de espacios | `access-movements`, `parking-stays` |
| Monitoring and Alerts | Reglas de alerta evaluadas automáticamente con datos reales | `alert-rules`, `alerts` |
| Notifications | Notificaciones automáticas de reservas, accesos y alertas | `notifications`, `notification-templates` |
| Analytics and Reporting | Métricas de ocupación y reportes calculados desde MySQL | `occupancy-metrics`, `reports` |

**Producción:** https://easypark-backend-qheu.onrender.com (la raíz redirige a la documentación Scalar).

## Requisitos

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`dotnet --version` ≥ 10.0)
- MySQL 8.x: con [Docker Desktop](https://www.docker.com/products/docker-desktop/) (recomendado) o una instalación local
- Git. Opcional: Python 3 para la prueba end-to-end (`scripts/e2e_check.py`)

## Instalación y ejecución local (recomendada para revisión)

```bash
git clone https://github.com/upc-pre-202620-1asi0730-8074-ApexCode/easypark-backend.git
cd easypark-backend

# 1. Variables locales (solo para Docker; .env nunca se sube a GitHub)
cp .env.example .env            # PowerShell: Copy-Item .env.example .env

# 2. Base de datos MySQL vacía en 127.0.0.1:3307 (Docker Desktop abierto)
docker compose up -d mysql

# 3. API en modo Development (usa EasyPark.Platform/appsettings.Development.json)
dotnet run --project EasyPark.Platform --launch-profile http
```

Al iniciar, la API **aplica automáticamente las migraciones** sobre la base vacía (16 tablas: 15 de negocio +
`__EFMigrationsHistory`), carga las plantillas de notificación y, solo en Development, datos de demostración
(`SeedDemoData=true`): `conductor.demo@easypark.local` y `operador.demo@easypark.local`, contraseña `Demo12345!`.

> `.env.example` ya trae `MYSQL_PASSWORD=easypark_local_dev_only`, la misma clave de
> `appsettings.Development.json`, para que el paso 3 funcione sin editar nada. Es una clave **solo local**.

| URL local | Uso |
|---|---|
| http://localhost:8080/scalar/v1 | Documentación principal (Scalar) |
| /swagger | Swagger UI (alternativa) |
| /openapi/v1.json | Documento OpenAPI 3 |
| /health/ready | Comprueba la conexión con MySQL |

### Alternativa: todo en Docker (modo Production)

```bash
cp .env.example .env     # cambia JWT_SECRET por 64 caracteres aleatorios
docker compose up --build -d
# API en http://localhost:8080/scalar/v1 (detén antes el "dotnet run" si usa el mismo puerto)
```

### Alternativa: MySQL instalado localmente

Crea la base y el usuario, y define la cadena de conexión sin modificar archivos versionados:

```sql
CREATE DATABASE easypark;
CREATE USER 'easypark'@'localhost' IDENTIFIED BY 'una-clave-local';
GRANT ALL ON easypark.* TO 'easypark'@'localhost';
```

```bash
# PowerShell: $env:ConnectionStrings__DefaultConnection="..."
export ConnectionStrings__DefaultConnection="Server=localhost;Port=3306;Database=easypark;User=easypark;Password=una-clave-local;SslMode=Preferred;AllowPublicKeyRetrieval=True;"
dotnet run --project EasyPark.Platform --launch-profile http
```

## Configuración

Toda la configuración puede sobrescribirse con variables de entorno (`Seccion__Clave`).

| Variable | Descripción | Valor por defecto |
|---|---|---|
| `ConnectionStrings__DefaultConnection` | Cadena de conexión MySQL (**obligatoria**) | — |
| `TokenSettings__Secret` | Secreto JWT, mínimo 32 caracteres (**obligatorio**; en producción no puede ser el de desarrollo) | — |
| `TokenSettings__ExpirationMinutes` | Vigencia del JWT de acceso | 480 |
| `Cors__AllowedOrigins` | Orígenes permitidos separados por coma (URL del frontend) | localhost:5173 |
| `Database__Migrate` | Aplica migraciones al iniciar | true |
| `SeedDemoData` | Datos de demostración (solo desarrollo) | false |
| `OpenApi__Enabled` | Publica Scalar, Swagger y OpenAPI | true |
| `Reservations__ExpirationWorkerEnabled` / `__ExpirationIntervalSeconds` | Vencimiento automático de reservas | true / 60 |
| `ExtendedFeatures__AlertWorkerEnabled` / `__AlertIntervalSeconds` | Evaluación periódica de reglas de alerta | true / 60 |
| `Notifications__DefaultLocale` | Idioma de las notificaciones automáticas (`es`/`en`) | es |

## Uso rápido de la API

1. `POST /api/v1/authentication/sign-up` con `{ "email", "password", "role": "DRIVER" | "OPERATOR_ADMIN" }`.
2. `POST /api/v1/authentication/sign-in` → copia `token`.
3. En Scalar pulsa **Authentication**, pega el token (sin la palabra *Bearer*) y prueba los endpoints.
4. Flujo típico: perfil → estacionamiento y espacios (operador) → vehículo y reserva (conductor) → ingreso y salida
   (operador) → alertas, notificaciones, métricas y reportes.

Listado completo de las 61 operaciones: [`docs/API-ENDPOINTS.md`](docs/API-ENDPOINTS.md).

### Errores e idiomas

Los errores siguen RFC 7807 (`application/problem+json`) con un `code` estable para el frontend y un `traceId`:

```json
{ "status": 409, "title": "Conflicto", "detail": "El espacio seleccionado no está disponible.",
  "code": "no-availability", "traceId": "0HN..." }
```

El idioma se elige con `Accept-Language: es` o `en` (o `?lang=es`); por defecto, inglés. La respuesta incluye
`Content-Language`.

### Alertas y notificaciones automáticas

- **Reglas** (`/alert-rules`, una por tipo y estacionamiento): `OCCUPANCY_HIGH` (umbral = % de ocupación),
  `LONG_STAY` (umbral = minutos dentro) y `ACCESS_REJECTED` (umbral = movimientos rechazados en la última hora).
- Se evalúan después de cada ingreso/salida, cada minuto (worker) y bajo demanda con
  `POST /api/v1/alerts/evaluation?parkingFacilityId={id}`. No se duplican alertas activas y se resuelven solas
  cuando la condición desaparece.
- Se generan notificaciones al confirmar, cancelar o vencer una reserva, al registrar ingreso/salida (con el monto
  cobrado) y al levantar una alerta (para el operador).

## Pruebas

```bash
dotnet test EasyPark.Platform.slnx -c Release      # 79 pruebas unitarias y de integración
./scripts/verify.sh                                # restore + build + test (PowerShell: scripts/verify.ps1)
```

- **Unitarias (`Tests/Domain`)**: reglas de los agregados, value objects, idioma.
- **Integración (`Tests/Integration`)**: levantan la API real en memoria (WebApplicationFactory + SQLite) y
  recorren los flujos HTTP completos, seguridad entre usuarios, alertas, notificaciones e idiomas.
- **End-to-end con MySQL real** (API ejecutándose en localhost; crea solo datos nuevos):

  ```bash
  python3 scripts/e2e_check.py create   # 46 comprobaciones de todos los contextos
  # reinicia la API
  python3 scripts/e2e_check.py verify   # comprueba que los datos persisten tras el reinicio
  ```

Las evidencias del Sprint 4 están en [`docs/evidencias/sprint4`](docs/evidencias/sprint4).

## Despliegue (Render + MySQL administrado)

El repositorio incluye `Dockerfile` (multi-stage, usuario no root) y el Blueprint `render.yaml`.

1. Crea una base MySQL 8 con TLS (por ejemplo Aiven) y un usuario con permisos para crear tablas.
2. En Render: **New → Blueprint** (o *Web Service* con runtime Docker) apuntando a este repositorio.
3. Define como variables **privadas**: `ConnectionStrings__DefaultConnection` (con `SslMode=Required`),
   `TokenSettings__Secret` (aleatorio, ≥ 32 caracteres) y `Cors__AllowedOrigins` (URL HTTPS de Firebase Hosting).
4. Tras el deploy verifica: `/health/ready`, `/scalar/v1`, `/openapi/v1.json` y una petición desde el frontend
   (CORS). Las migraciones se aplican solas al arrancar.

Detalles en [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md).

## Estructura

```
EasyPark.Platform/
  <BoundedContext>/Domain          agregados, value objects, comandos, consultas, repositorios
  <BoundedContext>/Application     servicios de comandos/consultas y fachadas ACL
  <BoundedContext>/Infrastructure  EF Core (MySQL), repositorios, workers
  <BoundedContext>/Interfaces      controladores REST, recursos y assemblers
  Shared/                          kernel compartido, AppDbContext, migraciones, middleware, idioma
EasyPark.Platform.Tests/           xUnit: Domain + Integration
scripts/                           verify, e2e_check.py, pruebas PowerShell
docs/                              endpoints, despliegue, seguridad de dependencias, evidencias
```

## Seguridad

- Contraseñas con BCrypt; JWT firmado HS256 con emisor, audiencia y expiración; refresh tokens guardados solo como
  hash SHA-256 y rotados en cada uso.
- Autorización por rol (`DRIVER`, `OPERATOR_ADMIN`, `OPERATOR_STAFF`) y por propietario: un conductor solo ve sus
  perfiles, vehículos, reservas y notificaciones; un operador solo sus estacionamientos y los datos asociados.
- Secretos solo por variables de entorno; `.env` está en `.gitignore`.
- Dependencias auditadas con `dotnet list package --vulnerable --include-transitive`
  (ver [`docs/SECURITY-DEPENDENCIES.md`](docs/SECURITY-DEPENDENCIES.md)).

## Equipo

ApexCode — UPC, curso 1ASI0730 Aplicaciones Web (2026-20).
