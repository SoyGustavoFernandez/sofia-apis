using MediatR;
using SOFIA.Application.Common.Behaviors;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Ventas.Commands.CreateVenta;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Enums;

namespace SOFIA.Application.Ventas.Commands.CompletarVenta;

public record CompletarVentaCommand(
    Guid VentaId,
    List<CreateVentaPagoDto> Pagos,
    List<CreateVentaDetailDto>? Detalles = null,
    Guid? ClienteId = null,
    Guid? AseguradoraId = null,
    decimal? MontoCubiertoSeguro = null,
    bool RecetaVerificada = false,
    TipoComprobante? TipoComprobante = null,
    ClienteFacturaDto? ClienteFactura = null) : ICommand<VentaCreadaDto>, IProtegeReservaStock, IAuditableCommand
{
    public AuditEntry? GetAuditEntry(object? resultValue) => new(AuditEventos.VentaCompletar, AuditTablas.Ventas, VentaId);
}
