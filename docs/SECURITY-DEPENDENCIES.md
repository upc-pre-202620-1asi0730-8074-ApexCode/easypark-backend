# Seguridad de dependencias (.NET)

Revisión del Sprint 4 con:

```bash
dotnet list EasyPark.Platform.slnx package --vulnerable --include-transitive
dotnet list EasyPark.Platform.slnx package --outdated
```

## Hallazgos y acciones (30/11/2026)

| Paquete | Antes | Severidad | Aviso | Acción |
|---|---|---|---|---|
| Microsoft.OpenApi (transitivo de Swashbuckle) | 2.3.0 | Alta | GHSA-v5pm-xwqc-g5wc | Referencia directa a **2.13.1** y Swashbuckle.AspNetCore **10.3.1** |
| SQLitePCLRaw.lib.e_sqlite3 (transitivo, solo pruebas) | 2.1.11 | Alta | GHSA-2m69-gcr7-jv3q | Microsoft.EntityFrameworkCore.Sqlite **10.0.15** |

Actualizaciones de parches dentro de la línea .NET 10 (sin cambios de versión mayor):

| Paquete | Antes | Ahora |
|---|---|---|
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.0 | 10.0.15 |
| Microsoft.EntityFrameworkCore / .Design | 10.0.7 | 10.0.15 |
| MySql.EntityFrameworkCore | 10.0.7 | 10.0.12 |
| Swashbuckle.AspNetCore | 10.1.0 | 10.3.1 |
| BCrypt.Net-Next | 4.0.3 | 4.2.0 |
| Microsoft.AspNetCore.Mvc.Testing (pruebas) | 10.0.0 | 10.0.15 |
| Microsoft.EntityFrameworkCore.Sqlite (pruebas) | 10.0.7 | 10.0.15 |

Resultado posterior: **ningún paquete vulnerable** en `EasyPark.Platform` ni en `EasyPark.Platform.Tests`
(ver `docs/evidencias/sprint4/dependencias-vulnerables.txt`). Las 79 pruebas y la prueba end-to-end con MySQL
pasan con las nuevas versiones.

No se migró a las versiones 11.x (ASP.NET Core / EF Core 11) porque implican cambio de framework y no corrigen
vulnerabilidades adicionales. Repetir la revisión antes de cada entrega.
