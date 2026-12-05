using FluentAssertions;
using MockQueryable.Moq;
using Moq;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Ventas.Common;

public class VentaAtencionProcessorTests
{
    private readonly Mock<IApplicationDbContext> _dbContextMock = new();

    [Theory]
    [InlineData(AfectacionIgv.Exonerado)]
    [InlineData(AfectacionIgv.Inafecto)]
    public async Task PrepararAsync_ServiceNotTaxed_SnapshotsItsAffectationOnTheSaleLine(AfectacionIgv afectacion)
    {
        var servicio = ServicioCatalogo.Create("Inyectable", 10, afectacionIgv: afectacion).Value!;
        _ = _dbContextMock.Setup(c => c.ServiciosCatalogo).Returns(new List<ServicioCatalogo> { servicio }.BuildMockDbSet().Object);
        _ = _dbContextMock.Setup(c => c.CitasServicio).Returns(new List<CitaServicio>().BuildMockDbSet().Object);
        var command = new CreateVentaCommand(null, null, [], [], Atencion: new CreateVentaAtencionDto(servicio.Id));

        var result = await VentaAtencionProcessor.PrepararAsync(_dbContextMock.Object, command, Guid.NewGuid(), CancellationToken.None);

        _ = result.IsSuccess.Should().BeTrue();
        _ = result.Value!.Linea.AfectacionIgv.Should().Be(afectacion);
    }
}
