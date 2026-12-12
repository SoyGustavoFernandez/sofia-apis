using FluentAssertions;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Empleados.Commands.CreateEmpleado;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Domain.Enums;

namespace SOFIA.UnitTests.Common.Behaviors;

public class AuditableCommandsTests
{
    [Theory]
    [InlineData(EstadoVenta.Completada, true)]
    [InlineData(EstadoVenta.Pendiente, false)]
    public void GetAuditEntry_Sale_RecordsOnlyCollectedSales(EstadoVenta estado, bool registrada)
    {
        var command = new CreateVentaCommand(null, null, [], [], estado);

        var entry = command.GetAuditEntry(new VentaCreadaDto(Guid.NewGuid(), null));

        _ = (entry is not null).Should().Be(registrada);
    }

    [Fact]
    public void GetAuditEntry_NewEmployee_PointsAtTheCreatedRow()
    {
        var id = Guid.NewGuid();

        var entry = new CreateEmpleadoCommand().GetAuditEntry(id);

        _ = entry.Should().Be(new AuditEntry(AuditEventos.EmpleadoCrear, AuditTablas.Empleados, id));
    }
}
