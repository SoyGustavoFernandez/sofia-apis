using SOFIA.Domain.Common;

namespace SOFIA.Domain.Entities;

public class Sucursal : BaseEntity
{
    private Sucursal() { } // Required for EF Core

    public Guid? EmpresaId { get; private set; }
    public virtual Empresa? Empresa { get; }

    public string Nombre { get; private set; } = string.Empty;
    public string Direccion_Fisica { get; private set; } = string.Empty;
    public string Numero_Licencia { get; private set; } = string.Empty;

    // Relationship with the manager (Employee)
    public Guid? Gerente_ID { get; private set; }
    public virtual Empleado? Gerente { get; }

    // SUNAT establishment code, 0000 is the fiscal address and annexes start at 0001
    public string? CodigoEstablecimiento { get; private set; }
    public string FormatoImpresion { get; private set; } = Enums.FormatoImpresion.Ticket80;

    // Base employees at this branch
    public virtual ICollection<Empleado> Empleados { get; private set; } = [];

    public static Result<Sucursal> Create(
        string nombre,
        string direccionFisica,
        string numeroLicencia,
        Guid? gerenteId = null,
        Guid? empresaId = null)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Result.Failure<Sucursal>(Error.Validation("Sucursal.Nombre", "Nombre is required."));
        }

        if (string.IsNullOrWhiteSpace(direccionFisica))
        {
            return Result.Failure<Sucursal>(Error.Validation("Sucursal.Direccion", "Direccion is required."));
        }

        if (string.IsNullOrWhiteSpace(numeroLicencia))
        {
            return Result.Failure<Sucursal>(Error.Validation("Sucursal.Licencia", "Licencia is required."));
        }

        return Result.Success(new Sucursal
        {
            Nombre = nombre,
            Direccion_Fisica = direccionFisica,
            Numero_Licencia = numeroLicencia,
            Gerente_ID = gerenteId,
            EmpresaId = empresaId,
            TenantId = empresaId
        });
    }

    // The first branch of a new company is born without a licence number; it becomes mandatory the first time the branch is edited
    public static Result<Sucursal> CreateSedePrincipal(string nombre, string direccionFisica, Guid empresaId)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Result.Failure<Sucursal>(Error.Validation("Sucursal.Nombre", "Nombre is required."));
        }

        if (string.IsNullOrWhiteSpace(direccionFisica))
        {
            return Result.Failure<Sucursal>(Error.Validation("Sucursal.Direccion", "Direccion is required."));
        }

        return Result.Success(new Sucursal
        {
            Nombre = nombre,
            Direccion_Fisica = direccionFisica,
            EmpresaId = empresaId,
            TenantId = empresaId
        });
    }

    public Result Update(
        string nombre,
        string direccionFisica,
        string numeroLicencia,
        Guid? gerenteId)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Result.Failure(Error.Validation("Sucursal.Nombre", "Nombre is required."));
        }

        if (string.IsNullOrWhiteSpace(direccionFisica))
        {
            return Result.Failure(Error.Validation("Sucursal.Direccion", "Direccion is required."));
        }

        if (string.IsNullOrWhiteSpace(numeroLicencia))
        {
            return Result.Failure(Error.Validation("Sucursal.Licencia", "Licencia is required."));
        }

        Nombre = nombre;
        Direccion_Fisica = direccionFisica;
        Numero_Licencia = numeroLicencia;
        Gerente_ID = gerenteId;

        return Result.Success();
    }

    // A null value keeps the stored one and an empty code removes it
    public Result ConfigurarFacturacion(string? codigoEstablecimiento, string? formatoImpresion)
    {
        if (!string.IsNullOrEmpty(codigoEstablecimiento) && (codigoEstablecimiento.Length != 4 || !codigoEstablecimiento.All(char.IsAsciiDigit)))
        {
            return Result.Failure(Error.Validation("Sucursal.CodigoEstablecimiento.Invalido", "The establishment code must be 4 digits."));
        }

        if (formatoImpresion is not null && !Enums.FormatoImpresion.EsValido(formatoImpresion))
        {
            return Result.Failure(Error.Validation("Sucursal.FormatoImpresion.Invalido", "The print format must be a4, ticket80 or ticket58."));
        }

        if (codigoEstablecimiento is not null)
        {
            CodigoEstablecimiento = codigoEstablecimiento.Length == 0 ? null : codigoEstablecimiento;
        }

        FormatoImpresion = formatoImpresion ?? FormatoImpresion;
        return Result.Success();
    }
}
