using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Security.Commands.Login;
using SOFIA.Domain.Common;
using SOFIA.Domain.Entities;
using SOFIA.Domain.ValueObjects;

namespace SOFIA.Application.Empresas.Commands.RegistrarEmpresa;

public record RegistrarEmpresaCommand : ICommand<LoginResult>
{
    // Minimum required
    public string NombreEmpresa { get; init; } = string.Empty;
    public string RUC { get; init; } = string.Empty;
    public string Usuario { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string AdminNombres { get; init; } = string.Empty;
    public string AdminApellidoPaterno { get; init; } = string.Empty;
    public string AdminEmail { get; init; } = string.Empty;
    public string DireccionSede { get; init; } = string.Empty;
    public bool AceptaTerminos { get; init; }

    // Optional â€” completable from the company profile after registration
    public string? AdminApellidoMaterno { get; init; }
    public string? NombreSede { get; init; }
    public string? NumeroLicencia { get; init; }

    // Plan id from the pricing page; missing or unknown ids fall back to farmacia
    public string? Plan { get; init; }
}
