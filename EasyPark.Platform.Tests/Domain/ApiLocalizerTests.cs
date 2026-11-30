using EasyPark.Platform.Shared.Infrastructure.Interfaces.ASP.Localization;

namespace EasyPark.Platform.Tests.Domain;

public class ApiLocalizerTests
{
    [Theory]
    [InlineData(null, null, "en")]
    [InlineData(null, "es-PE,es;q=0.9,en;q=0.8", "es")]
    [InlineData(null, "en-US,en;q=0.9,es;q=0.8", "en")]
    [InlineData(null, "fr-FR,es;q=0.5", "es")]
    [InlineData(null, "fr-FR,de;q=0.5", "en")]
    [InlineData(null, "en;q=0.2,es;q=0.7", "es")]
    [InlineData("es", "en-US", "es")]
    [InlineData("EN", "es", "en")]
    [InlineData("xx", "es", "es")]
    public void Resolves_the_requested_language(string? query, string? header, string expected)
    {
        Assert.Equal(expected, ApiLocalizer.ResolveLanguage(query, header));
    }

    [Theory]
    [InlineData("The field 'startAt' is required.", "El campo 'startAt' es obligatorio.")]
    [InlineData("The code B-02 already exists in this facility.", "El código B-02 ya existe en este estacionamiento.")]
    [InlineData("A ACTIVE reservation cannot be cancelled.", "Una reserva ACTIVE no se puede cancelar.")]
    [InlineData("The duration must be between 15 and 1440 minutes.", "La duración debe estar entre 15 y 1440 minutos.")]
    [InlineData("Reservation not found.", "Reserva no encontrada.")]
    public void Translates_domain_messages_to_spanish(string english, string spanish)
    {
        Assert.Equal(spanish, ApiLocalizer.Translate(english, ApiLocalizer.Spanish));
        Assert.Equal(english, ApiLocalizer.Translate(english, ApiLocalizer.English));
    }

    [Fact]
    public void Unknown_messages_are_kept()
    {
        Assert.Equal("Something new.", ApiLocalizer.Translate("Something new.", ApiLocalizer.Spanish));
    }
}
