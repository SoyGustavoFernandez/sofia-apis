namespace SOFIA.Application.Common.Models;

/// <summary>Stable security audit event types stored in Auditoria_Eventos_Seguridad.Tipo_Accion.</summary>
public static class AuditEventos
{
    public const string VentaAnular = "VENTA_ANULAR";
    public const string VentaLoteOmitido = "VENTA_LOTE_OMITIDO";
    public const string DevolucionProcesar = "DEVOLUCION_PROCESAR";
    public const string StockAjustar = "STOCK_AJUSTAR";
    public const string CajaAperturar = "CAJA_APERTURAR";
    public const string CajaCerrar = "CAJA_CERRAR";
    public const string PermisoAsignar = "PERMISO_ASIGNAR";
    public const string PermisoRevocar = "PERMISO_REVOCAR";
    public const string RolAsignarCuenta = "ROL_ASIGNAR_CUENTA";
    public const string RolQuitarCuenta = "ROL_QUITAR_CUENTA";
    public const string RolSucursales = "ROL_SUCURSALES";
    public const string RolCrear = "ROL_CREAR";
    public const string RolActualizar = "ROL_ACTUALIZAR";
    public const string RolEliminar = "ROL_ELIMINAR";
    public const string CuentaRegistrar = "CUENTA_REGISTRAR";
    public const string CuentaActualizar = "CUENTA_ACTUALIZAR";
    public const string CuentaEliminar = "CUENTA_ELIMINAR";
    public const string CuentaSucursalAsignar = "CUENTA_SUC_ASIGNAR";
    public const string CuentaSucursalQuitar = "CUENTA_SUC_QUITAR";
    public const string ClaveCambiar = "CLAVE_CAMBIAR";
    public const string ClaveRestablecer = "CLAVE_RESTABLECER";
    public const string SerieCrear = "SERIE_CREAR";
    public const string SerieActualizar = "SERIE_ACTUALIZAR";
    public const string SerieEliminar = "SERIE_ELIMINAR";
    public const string EmpresaActualizar = "EMPRESA_ACTUALIZAR";
    public const string EmpresaActivar = "EMPRESA_ACTIVAR";
    public const string EmpresaExtenderPrueba = "EMPRESA_EXT_PRUEBA";
    public const string EmpresaSuspender = "EMPRESA_SUSPENDER";
    public const string EmpresaCancelar = "EMPRESA_CANCELAR";
    public const string EmpresaAjustarLimites = "EMPRESA_LIMITES";
    public const string EmpresaPaqueteIa = "EMPRESA_PAQUETE_IA";
    public const string PagoConfigGuardar = "PAGO_CONFIG_GUARDAR";
    public const string DatosTitularGuardar = "DATOS_TITULAR_GUARDAR";
    public const string SunatConfigGuardar = "SUNAT_CONFIG_GUARDAR";
    public const string SunatEnvioReintentar = "SUNAT_ENVIO_REINTENTAR";
    public const string SunatComprobanteReemitir = "SUNAT_REEMITIR";
    public const string SunatNotaAnulacion = "SUNAT_NOTA_ANULACION";
    public const string LoginOk = "LOGIN_OK";
    public const string LoginFallido = "LOGIN_FALLIDO";
    public const string CuentaBloqueo = "CUENTA_BLOQUEO";
    public const string Logout = "LOGOUT";
    public const string SesionReuso = "SESION_REUSO";
    public const string EmpresaRegistrar = "EMPRESA_REGISTRAR";
    public const string RecetaIaActivar = "RECETA_IA_ACTIVAR";
    public const string RecetaIaDesactivar = "RECETA_IA_DESACTIVAR";
    public const string EmpleadoCrear = "EMPLEADO_CREAR";
    public const string EmpleadoActualizar = "EMPLEADO_ACTUALIZAR";
    public const string EmpleadoEliminar = "EMPLEADO_ELIMINAR";
    public const string CuarentenaAislar = "CUARENTENA_AISLAR";
    public const string CuarentenaResolver = "CUARENTENA_RESOLVER";
    public const string ActaDestruccion = "ACTA_DESTRUCCION";
    public const string VentaCrear = "VENTA_CREAR";
    public const string VentaCompletar = "VENTA_COMPLETAR";

    // Every defined event type, so the audit screen can offer them as a filter
    public static IReadOnlyList<string> Todos { get; } = [.. typeof(AuditEventos)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral)
        .Select(f => (string)f.GetRawConstantValue()!)
        .Order()];
}
