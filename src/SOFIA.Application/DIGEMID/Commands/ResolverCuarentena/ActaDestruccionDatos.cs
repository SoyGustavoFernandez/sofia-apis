namespace SOFIA.Application.DIGEMID.Commands.ResolverCuarentena;

public record ActaDestruccionDatos(
    string NumeroResolucionInterna,
    string EmpresaResiduosBiocontaminados,
    string? ManifiestoTransporteDoc,
    DateTime FechaEjecucion,
    Guid RegenteResponsableId);
