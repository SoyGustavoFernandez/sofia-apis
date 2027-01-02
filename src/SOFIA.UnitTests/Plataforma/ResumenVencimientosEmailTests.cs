using FluentAssertions;
using SOFIA.Application.Plataforma.Notifications;

namespace SOFIA.UnitTests.Plataforma;

public class ResumenVencimientosEmailTests
{
    [Fact]
    public void Build_ShouldFlagTheCompaniesThatCannotBeNotified()
    {
        var mensaje = ResumenVencimientosEmail.Build("duenio@sofia.test", [], [new EmpresaPorEliminarResumen("Botica <Sol>", "20123456789", "", new DateOnly(2026, 9, 1), 30)]);

        _ = mensaje.Subject.Should().Be("Kompila Farmacia: 1 por eliminar");
        _ = mensaje.TextBody.Should().Contain("01/09/2026").And.Contain("SIN CORREO");
        _ = mensaje.HtmlBody.Should().Contain("Botica &lt;Sol&gt;").And.NotContain("próximos 7 días");
    }
}
