# Sprint 4 — Backend (responsable: Sergio Evangelista)

Resultado esperado: backend completamente funcional, seguro, documentado, comprobado y desplegado.

Leyenda: ✅ hecho y comprobado · 🟡 hecho en el código, falta verificarlo en Render · ⬜ pendiente manual.

| N.º | Actividad | Estado | Qué se hizo / evidencia |
|---:|---|:---:|---|
| 1 | Documentación mediante Scalar | 🟡 | Scalar es la documentación principal (`/` → `/scalar/v1`), con esquema Bearer preseleccionado y token persistente. Mismo OpenAPI en Development y Production. Falta captura en Render. |
| 2 | Documentación de endpoints | ✅ | Las 61 operaciones tienen descripción, parámetros, métodos, códigos de respuesta (400/401/403/500 añadidos por filtro global), seguridad JWT y encabezado `Accept-Language`. `docs/API-ENDPOINTS.md` se generó desde `/openapi/v1.json`. |
| 3 | Configuración de MySQL | ✅ | Cadena por `ConnectionStrings__DefaultConnection` (Development, Docker, MySQL local o Render). Probado con MySQL 8.0 real. |
| 4 | Validación de migraciones | ✅ | BD vacía → 2 migraciones aplicadas → 15 tablas + historial. Esquema comparado con el modelo EF Core: 0 diferencias de columnas, FK e índices. `validacion-migraciones.txt`, `mysql-tablas.txt`. |
| 5 | Configuración del entorno local | ✅ | `.env.example` funcional, `appsettings.Development.json`, `launchSettings` abre Scalar, README con pasos (Docker, MySQL local, todo en Docker). Scripts `verify` corregidos a `.slnx`. |
| 6 | Identity and Access Management | ✅ | Registro, login, cambio de contraseña, JWT, refresh token rotativo y roles: pruebas de integración + e2e. |
| 7 | Profiles and Vehicles | ✅ | Perfil único por cuenta, placas únicas, propiedad de vehículos: pruebas + e2e. |
| 8 | Parking Management | ✅ | Estacionamientos, espacios, tarifas y disponibilidad: pruebas + e2e. |
| 9 | Reservations | ✅ | Creación, cancelación, vencimiento automático; doble reserva del mismo espacio → 409. |
| 10 | Access Control | ✅ | Ingreso, salida, permanencia, cobro por minutos y liberación del espacio. |
| 11 | Monitoring and Alerts | ✅ | **Nuevo:** evaluación automática de reglas `OCCUPANCY_HIGH`, `LONG_STAY`, `ACCESS_REJECTED` con datos reales (tras cada movimiento, cada minuto y `POST /alerts/evaluation`), sin duplicados y con resolución automática. |
| 12 | Notifications | ✅ | **Nuevo:** notificaciones automáticas de reserva confirmada/cancelada/vencida, ingreso, salida (con monto) y alerta. Plantillas es/en. |
| 13 | Analytics and Reporting | ✅ | Métricas y reportes calculados desde MySQL (e2e: movimientos, estancias e ingresos reales). |
| 14 | Seguridad y autorización | ✅ | Aislamiento entre conductores y entre operadores comprobado. **Corregido:** un OPERATOR_ADMIN podía enviar notificaciones a cualquier cuenta; ahora solo a conductores con reservas en sus estacionamientos. 401/403 con formato problem+json. |
| 15 | Integridad de persistencia | ✅ | `e2e-mysql-persistencia-reinicio.txt`: 9/9 comprobaciones tras reiniciar la API. |
| 16 | Pruebas automatizadas | ✅ | 79/79 pruebas (56 originales + 23 nuevas). `pruebas-automatizadas.txt`. |
| 17 | Seguridad de dependencias | ✅ | 2 vulnerabilidades altas corregidas, parches .NET 10 aplicados, 0 vulnerables. `docs/SECURITY-DEPENDENCIES.md`. |
| 18 | Internacionalización | ✅ | Errores en inglés y español por `Accept-Language` / `?lang=`, incluidos 400 de validación, 401 y 403; `Content-Language` en la respuesta. |
| 19 | Documentación técnica | ✅ | `README.md` (requisitos, instalación, configuración, ejecución, pruebas, despliegue), `docs/DEPLOYMENT.md`. |
| 20 | Despliegue definitivo | ⬜ | Hacer merge y redeploy en Render; revisar `ExtendedFeatures__AlertWorkerEnabled=true`. Checklist en `docs/DEPLOYMENT.md`. |
| 21 | Evidencias técnicas | 🟡 | Evidencias de pruebas, MySQL y dependencias en esta carpeta. Faltan capturas de Scalar en Render y de MySQL Workbench del entorno de producción. |
| 22 | Regularización de entrevistas | ⬜ | No es parte del backend: completar enlaces, duraciones, datos y capturas de Fabio Calderón y Esteban Chávez en el informe. |

## Archivos de esta carpeta

| Archivo | Contenido |
|---|---|
| `pruebas-automatizadas.txt` | Resultado de `dotnet test` (79 pruebas) |
| `e2e-mysql-flujo-completo.txt` | 46 comprobaciones end-to-end contra la API con MySQL 8.0 |
| `e2e-mysql-persistencia-reinicio.txt` | 9 comprobaciones después de reiniciar la API |
| `mysql-tablas.txt` | Tablas creadas por las migraciones e historial de migraciones |
| `validacion-migraciones.txt` | Comparación del esquema migrado con el modelo EF Core |
| `dependencias-vulnerables.txt` / `dependencias-versiones.txt` | Auditoría de paquetes NuGet |
