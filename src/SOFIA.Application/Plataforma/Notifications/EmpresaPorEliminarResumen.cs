namespace SOFIA.Application.Plataforma.Notifications;

public record EmpresaPorEliminarResumen(string Nombre, string Ruc, string Correos, DateOnly Eliminacion, int DiasRestantes);
