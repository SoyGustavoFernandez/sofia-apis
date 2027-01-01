using FluentValidation;
using MediatR;
using SOFIA.Application.Common.Behaviors;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Application.Ventas.Common;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.Enums;
using System.Text.Json;

namespace SOFIA.Application.Ventas.Commands.CreateVenta;

public record CreateVentaCommand(
    Guid? ClienteId,
    Guid? SesionId,
    List<CreateVentaDetailDto> Detalles,
    List<CreateVentaPagoDto> Pagos,
    EstadoVenta Estado = EstadoVenta.Completada,
    Guid? AseguradoraId = null,
    decimal? MontoCubiertoSeguro = null,
    bool RecetaVerificada = false,
    CreateVentaAtencionDto? Atencion = null,
    TipoComprobante? TipoComprobante = null,
    ClienteFacturaDto? ClienteFactura = null) : ICommand<VentaCreadaDto>, IProtegeReservaStock, IAuditableCommand
{
    // A parked sale moves no money yet, so only a collected one is recorded
    public AuditEntry? GetAuditEntry(object? resultValue) =>
        Estado == EstadoVenta.Completada && resultValue is VentaCreadaDto venta ? new(AuditEventos.VentaCrear, AuditTablas.Ventas, venta.VentaId) : null;
}

// The service performed and charged in this sale; its price comes from the catalog
public record CreateVentaAtencionDto(
    Guid ServicioId,
    Guid? CitaId = null,
    OrigenMedicamento? Origen = null,
    Guid? LoteId = null,
    string? MedicamentoTraido = null,
    string? Dosis = null,
    string? Resultado = null,
    Guid? VentaPreviaId = null);

public record CreateVentaPagoDto(MetodoPago MetodoPago, decimal MontoPagado, string? ReferenciaOperacion);

public record VentaCreadaDto(Guid VentaId, ComprobanteEmitidoDto? Comprobante);

// Price and cost are resolved server-side from the catalog, so the client cannot send them
public record CreateVentaDetailDto(
    Guid LoteId,
    decimal Cantidad,
    Guid? RecetaId = null,
    Guid? PresentacionVentaId = null,
    decimal? DescuentoPorcentaje = null,
    decimal? DescuentoMonto = null,
    string? DescuentoMotivo = null);
