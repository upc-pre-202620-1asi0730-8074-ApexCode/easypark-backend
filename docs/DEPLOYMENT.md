# Guía de despliegue para EasyPark

## Local con Docker

Copiar `.env.example` a `.env`, cambiar `JWT_SECRET` y ejecutar `docker compose up --build -d` desde la raíz del
repositorio. La API espera a que MySQL esté saludable y aplica las migraciones al iniciar. Comprobar
`http://localhost:8080/health/ready` y `http://localhost:8080/scalar/v1`.

## MySQL remoto (Aiven u otro proveedor)

Crear una base MySQL 8 con TLS, un usuario de aplicación con permisos para crear tablas y ejecutar migraciones, y
restringir las IP si el proveedor lo permite. Configurar **fuera de Git** la variable privada
`ConnectionStrings__DefaultConnection`, por ejemplo
`Server=<host>;Port=<port>;Database=easypark;User=<user>;Password=<secret>;SslMode=Required;`.

En MySQL Workbench se pueden comprobar las 16 tablas (15 de negocio + `__EFMigrationsHistory`):

```sql
SELECT table_name, table_rows FROM information_schema.tables WHERE table_schema = 'easypark' ORDER BY 1;
SELECT * FROM __EFMigrationsHistory;   -- 20261025150000_InitialCreate y 20261102000000_ExtendedFeatures
```

## Render (backend)

Usar el Blueprint `render.yaml` o crear un *Web Service* con runtime Docker y el `Dockerfile` de la raíz.

| Variable | Valor |
|---|---|
| `ConnectionStrings__DefaultConnection` | Privada, con `SslMode=Required` |
| `TokenSettings__Secret` | Privada, aleatoria, ≥ 32 caracteres y distinta del secreto de desarrollo |
| `Cors__AllowedOrigins` | URL HTTPS exacta de Firebase Hosting (sin `/` final), separadas por coma si son varias |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Database__Migrate` | `true` |
| `SeedDemoData` | `false` |
| `ExtendedFeatures__AlertWorkerEnabled` | `true` (evaluación periódica de alertas) |
| `Notifications__DefaultLocale` | `es` |

El Sprint 4 **no agrega migraciones**: las dos plantillas nuevas de notificación (`RESERVATION_CANCELLED`,
`RESERVATION_EXPIRED`) se insertan solas al arrancar, sin borrar datos.

Verificación después del deploy:

1. `GET /health/ready` → `{"status":"ready","database":"connected"}`.
2. `GET /` redirige a `/scalar/v1`; Scalar carga y lista las 61 operaciones.
3. `GET /openapi/v1.json` responde 200.
4. CORS: desde la web en Firebase, iniciar sesión y revisar en DevTools que la petición a Render no tenga errores
   CORS (encabezado `Access-Control-Allow-Origin` igual al dominio de Firebase).
5. Desde Scalar: `sign-up` → `sign-in` → Authentication → un `GET /api/v1/parking-facilities` con 200.

## Firebase Hosting (frontend Vue)

En el repositorio `easypark-webapp`, configurar `VITE_EASYPARK_API_URL=https://<tu-render>/api/v1`, ejecutar
`npm ci && npm run build` y desplegar con Firebase CLI. Validar que el navegador consulte Render y no
`localhost` o json-server.

## Pruebas antes de entregar

- `dotnet build EasyPark.Platform.slnx -c Release`
- `dotnet test EasyPark.Platform.slnx -c Release` (79 pruebas)
- `python3 scripts/e2e_check.py create` y, tras reiniciar la API, `python3 scripts/e2e_check.py verify`
- `dotnet list EasyPark.Platform.slnx package --vulnerable --include-transitive`
