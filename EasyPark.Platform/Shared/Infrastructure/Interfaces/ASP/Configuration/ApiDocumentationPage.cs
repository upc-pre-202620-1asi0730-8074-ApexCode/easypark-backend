namespace EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Configuration;

/// <summary>
///     Scalar API reference page (main API documentation, served at <c>/scalar/v1</c> and as the root redirect).
///     It is loaded from the jsDelivr CDN and reads the same OpenAPI document as Swagger UI
///     (<c>/openapi/v1.json</c>), so it works identically in Development and in Production (Render).
///     The Bearer scheme is preselected and the token is kept between reloads.
/// </summary>
public static class ApiDocumentationPage
{
    public const string ScalarHtml = """
        <!doctype html>
        <html lang="es">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <title>EasyPark API - Scalar</title>
        </head>
        <body>
          <div id="app"></div>
          <script src="https://cdn.jsdelivr.net/npm/@scalar/api-reference"></script>
          <script>
            Scalar.createApiReference('#app', {
              url: '/openapi/v1.json',
              title: 'EasyPark Platform API',
              authentication: { preferredSecurityScheme: 'Bearer' },
              persistAuth: true,
              defaultHttpClient: { targetKey: 'js', clientKey: 'fetch' }
            });
          </script>
        </body>
        </html>
        """;
}
