using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Infrastructure.Pdf;

public sealed class OrdenCompraPdfGenerator : IOrdenCompraPdfGenerator
{
    private const string Azul = "#0B57A4";
    private const string AzulSuave = "#EAF2FB";
    private const string Gris = "#6B7280";
    private const string Borde = "#D6DEE8";

    // Peru has no daylight saving, so the printed date is always UTC-5
    private static readonly TimeSpan HoraPeru = TimeSpan.FromHours(-5);

    // Community licence: free for businesses under 1M USD of yearly revenue
    static OrdenCompraPdfGenerator() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Generar(OrdenCompraPdf orden) => Document.Create(documento => documento.Page(pagina =>
    {
        pagina.Size(PageSizes.A4);
        pagina.Margin(36);
        pagina.DefaultTextStyle(t => t.FontSize(10));

        pagina.Header().Element(c => Cabecera(c, orden));
        pagina.Content().PaddingTop(16).Column(columna =>
        {
            columna.Spacing(16);
            columna.Item().Element(c => Partes(c, orden));
            columna.Item().Element(c => Productos(c, orden));
            if (!string.IsNullOrWhiteSpace(orden.Notas))
            {
                columna.Item().Background(AzulSuave).Padding(10).Column(notas =>
                {
                    _ = notas.Item().Text("NOTAS").FontSize(8).Bold().FontColor(Azul);
                    _ = notas.Item().PaddingTop(2).Text(orden.Notas);
                });
            }
        });

        pagina.Footer().BorderTop(0.5f).BorderColor(Borde).PaddingTop(6).Row(fila =>
        {
            _ = fila.RelativeItem().Text(orden.EsDevolucion ? "Por favor confirme la recepción de esta devolución." : "Por favor confirme la recepción de este pedido.").FontSize(8).FontColor(Gris);
            fila.ConstantItem(80).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8).FontColor(Gris));
                _ = t.Span("Página ");
                _ = t.CurrentPageNumber();
                _ = t.Span(" de ");
                _ = t.TotalPages();
            });
        });
    })).GeneratePdf();

    private static void Cabecera(IContainer contenedor, OrdenCompraPdf orden) =>
        contenedor.BorderBottom(2).BorderColor(Azul).PaddingBottom(12).Row(fila =>
        {
            fila.RelativeItem().Column(columna =>
            {
                _ = columna.Item().Text(orden.Empresa).FontSize(18).Bold().FontColor(Azul);
                if (!string.IsNullOrWhiteSpace(orden.Ruc))
                {
                    _ = columna.Item().Text($"RUC {orden.Ruc}").FontColor(Gris);
                }
            });
            fila.ConstantItem(190).Column(columna =>
            {
                _ = columna.Item().AlignRight().Text(orden.EsDevolucion ? "DEVOLUCIÓN A PROVEEDOR" : "ORDEN DE COMPRA").FontSize(9).Bold().FontColor(Gris);
                _ = columna.Item().AlignRight().Text(orden.Numero).FontSize(20).Bold();
                _ = columna.Item().AlignRight().Text($"Fecha: {orden.Fecha.ToOffset(HoraPeru).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
            });
        });

    private static void Partes(IContainer contenedor, OrdenCompraPdf orden) => contenedor.Row(fila =>
    {
        fila.Spacing(12);
        fila.RelativeItem().Border(0.5f).BorderColor(Borde).Padding(10).Column(columna =>
        {
            _ = columna.Item().Text("PROVEEDOR").FontSize(8).Bold().FontColor(Azul);
            _ = columna.Item().PaddingTop(3).Text(orden.Proveedor).Bold();
            _ = columna.Item().Text($"RUC {orden.ProveedorRuc}").FontColor(Gris);
        });
        fila.RelativeItem().Border(0.5f).BorderColor(Borde).Padding(10).Column(columna =>
        {
            _ = columna.Item().Text(orden.EsDevolucion ? "DEVUELVE" : "ENTREGAR EN").FontSize(8).Bold().FontColor(Azul);
            _ = columna.Item().PaddingTop(3).Text(orden.Sucursal).Bold();
            _ = columna.Item().Text(orden.Direccion).FontColor(Gris);
            if (orden.FechaEntregaEsperada is { } entrega)
            {
                _ = columna.Item().PaddingTop(3).Text($"Fecha esperada: {entrega.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}").Bold();
            }
        });
    });

    private static void Productos(IContainer contenedor, OrdenCompraPdf orden) => contenedor.Table(tabla =>
    {
        tabla.ColumnsDefinition(c =>
        {
            c.ConstantColumn(32);
            c.RelativeColumn(5);
            c.RelativeColumn(2);
            c.ConstantColumn(70);
        });

        tabla.Header(cabecera =>
        {
            static IContainer Titulo(IContainer celda)
            {
                return celda.Background(Azul).PaddingVertical(6).PaddingHorizontal(6)
                .DefaultTextStyle(t => t.FontColor(Colors.White).Bold());
            }

            _ = cabecera.Cell().Element(Titulo).Text("#");
            _ = cabecera.Cell().Element(Titulo).Text("Producto");
            _ = cabecera.Cell().Element(Titulo).Text(orden.EsDevolucion ? "Lote" : "Unidad");
            _ = cabecera.Cell().Element(Titulo).AlignRight().Text("Cantidad");
        });

        for (var i = 0; i < orden.Lineas.Count; i++)
        {
            var linea = orden.Lineas[i];
            var fondo = i % 2 == 0 ? "#FFFFFF" : AzulSuave;
            IContainer Celda(IContainer celda)
            {
                return celda.Background(fondo).BorderBottom(0.5f).BorderColor(Borde).PaddingVertical(6).PaddingHorizontal(6);
            }

            _ = tabla.Cell().Element(Celda).Text((i + 1).ToString(CultureInfo.InvariantCulture));
            _ = tabla.Cell().Element(Celda).Text(linea.Producto);
            _ = tabla.Cell().Element(Celda).Text(orden.EsDevolucion ? linea.Unidad.Replace("Lote ", string.Empty, StringComparison.Ordinal) : linea.Unidad);
            _ = tabla.Cell().Element(Celda).AlignRight().Text(linea.Cantidad.ToString("0.####", CultureInfo.InvariantCulture)).Bold();
        }
    });
}
