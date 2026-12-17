namespace SOFIA.Application.Security;

// Roles every new company starts with, so it does not have to tick dozens of permissions by hand
public static class RolesBase
{
    public sealed record Definicion(string Nombre, string Descripcion, int NivelJerarquia, IReadOnlyList<(string Module, string Action)> Permisos);

    private const string Leer = "Leer";

    // Manager keeps everything except managing roles and accounts, editing the company and the audit purge
    private static readonly HashSet<string> ModulosSoloAdmin = ["Seguridad", "Auditoria"];

    private static readonly (string Module, string Action) EmpresaActualizar = ("Empresas", "Actualizar");

    public static IReadOnlyList<Definicion> Crear(IReadOnlyList<(string Module, string Action)> catalogo) =>
    [
        new("Gerente", "Gerente de Sucursal - Gestión Operativa", 80,
            [.. catalogo.Where(p => !ModulosSoloAdmin.Contains(p.Module) && p != EmpresaActualizar)]),
        new("Farmaceutico", "Químico Farmacéutico - Responsable Clínico y Regencia", 70, Farmaceutico),
        new("Tecnico", "Técnico en Farmacia - Logística e Inventario", 50, Tecnico),
        new("Cajero", "Vendedor / Cajero - Atención al Público y POS", 30, Cajero),
        new("Auditor", "Auditor Externo - Solo Lectura y Reportes", 10,
            [.. catalogo.Where(p => p.Action == Leer && p.Module != "Seguridad")]),
    ];

    private static readonly (string, string)[] Farmaceutico =
    [
        ("Recetas", Leer), ("Recetas", "Crear"), ("Recetas", "Actualizar"), ("Recetas", "Eliminar"), ("Recetas", "Analizar"),
        ("Pacientes", Leer), ("Pacientes", "Crear"), ("Pacientes", "Actualizar"),
        ("ProfesionalesSalud", Leer), ("ProfesionalesSalud", "Crear"), ("ProfesionalesSalud", "Actualizar"),
        ("FormulacionesClinicas", Leer), ("FormulacionesClinicas", "Crear"), ("FormulacionesClinicas", "Actualizar"), ("FormulacionesClinicas", "Eliminar"),
        ("Magistrales", Leer), ("Magistrales", "IniciarOrdenMagistral"), ("Magistrales", "CompletarOrdenMagistral"),
        ("Servicios", Leer), ("Servicios", "Crear"), ("Servicios", "Actualizar"), ("Servicios", "AgendarServicio"), ("Servicios", "RegistrarInmunizacion"),
        ("DIGEMID", Leer), ("DIGEMID", "AislarLoteCuarentena"), ("DIGEMID", "GenerarActaDestruccion"),
        ("Ventas", Leer), ("Ventas", "Crear"),
        ("POS", Leer),
        ("Devoluciones", Leer), ("Devoluciones", "ProcesarDevolucion"),
        ("Inventarios", Leer), ("Inventarios", "Actualizar"),
        ("Transferencias", Leer), ("Transferencias", "Crear"), ("Transferencias", "Actualizar"),
        // Lists the screens above fill from other modules
        ("Medicamentos", Leer), ("Seguros", Leer), ("IngredientesActivos", Leer), ("UnidadesMedida", Leer),
        ("Laboratorios", Leer), ("Sucursales", Leer), ("PresentacionesVenta", Leer), ("JerarquiasUoM", Leer), ("Empleados", Leer),
    ];

    private static readonly (string, string)[] Tecnico =
    [
        ("Inventarios", Leer), ("Inventarios", "Crear"), ("Inventarios", "Actualizar"),
        ("Transferencias", Leer), ("Transferencias", "Crear"), ("Transferencias", "Actualizar"),
        ("Proveedores", Leer), ("Proveedores", "RegistrarPrecioProveedor"),
        ("DIGEMID", Leer),
        // Lists the screens above fill from other modules
        ("Medicamentos", Leer), ("UnidadesMedida", Leer), ("JerarquiasUoM", Leer),
        ("PresentacionesVenta", Leer), ("Laboratorios", Leer), ("Sucursales", Leer),
    ];

    private static readonly (string, string)[] Cajero =
    [
        ("Ventas", Leer), ("Ventas", "Crear"), ("Ventas", "Actualizar"),
        ("POS", Leer), ("POS", "AperturarCaja"), ("POS", "CerrarCaja"),
        ("Pacientes", Leer), ("Pacientes", "Crear"),
        ("Recetas", Leer), ("Recetas", "Crear"), ("Recetas", "Analizar"),
        ("Devoluciones", Leer),
        // Lists the sale screen fills from other modules
        ("Seguros", Leer), ("Medicamentos", Leer), ("PresentacionesVenta", Leer),
    ];
}
