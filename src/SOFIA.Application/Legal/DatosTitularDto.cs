namespace SOFIA.Application.Legal;

/// <summary>Public identification of the platform operator; every field is null until it is saved.</summary>
public record DatosTitularDto(string? RazonSocial, string? Ruc, string? Domicilio, string? Correo, string? Telefono);
