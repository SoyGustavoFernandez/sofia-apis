using FluentValidation;
using MediatR;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Medicamentos.Commands.UpdateMedicamento;

public record UpdateMedicamentoCommand(
    Guid Id,
    string CodigoNacional,
    string NombreComercial,
    Guid LaboratorioId,
    Guid UnidadBaseId,
    Domain.Enums.CondicionVenta CondicionVenta,
    decimal PrecioVentaBase,
    Domain.Enums.AfectacionIgv? AfectacionIgv = null) : ICommand;

// Validator = pipeline fast-fail; entity method = domain invariant. Both layers are intentional.
