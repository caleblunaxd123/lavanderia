using ClosedXML.Excel;
using Lavanderia.Api.Infrastructure;

namespace Lavanderia.Api.Tests;

/// <summary>El Excel exportado debe tener celdas con tipo real (números, fechas), no texto, para poder analizarlo.</summary>
public class ExcelReporteTests
{
    private static IXLWorksheet Abrir(byte[] bytes)
    {
        var wb = new XLWorkbook(new MemoryStream(bytes));
        return wb.Worksheets.Last();   // la hoja de datos es la última; "Resumen" va primero
    }

    [Fact]
    public void ReporteEnTexto_ConvierteSolesFechasPorcentajesYNumerosEnCeldasReales()
    {
        var columnas = new List<string> { "N°", "Cliente", "Fecha", "Total", "Cantidad vendida", "Margen %" };
        var filas = new List<Dictionary<string, string>>
        {
            new() { ["N°"] = "#488", ["Cliente"] = "ESTEBAN", ["Fecha"] = "01/11/2026 09:05", ["Total"] = "S/ 1,234.50", ["Cantidad vendida"] = "3", ["Margen %"] = "12.5%" },
            new() { ["N°"] = "#489", ["Cliente"] = "ANA", ["Fecha"] = "02/11/2026 10:30", ["Total"] = "S/ 10.00", ["Cantidad vendida"] = "2", ["Margen %"] = "50%" },
        };

        var ws = Abrir(ExcelReporte.Construir("LAVIXA", "Reporte de prueba", "Período", columnas, filas));

        // Cabecera en la fila 6; datos desde la 7.
        Assert.Equal("Total", ws.Cell(6, 4).GetString());
        Assert.Equal(XLDataType.Number, ws.Cell(7, 4).DataType);
        Assert.Equal(1234.50, ws.Cell(7, 4).GetDouble(), 2);
        Assert.Equal(XLDataType.DateTime, ws.Cell(7, 3).DataType);
        Assert.Equal(new DateTime(2026, 11, 1, 9, 5, 0), ws.Cell(7, 3).GetDateTime());
        Assert.Equal(XLDataType.Number, ws.Cell(7, 5).DataType);
        Assert.Equal(0.125, ws.Cell(7, 6).GetDouble(), 4);
        // "#488" es un identificador: se queda como texto.
        Assert.Equal(XLDataType.Text, ws.Cell(7, 1).DataType);
        // Fila de totales con fórmula sobre las columnas sumables.
        Assert.Equal("TOTAL", ws.Cell(9, 1).GetString());
        Assert.Contains("SUBTOTAL", ws.Cell(9, 4).FormulaA1);
        Assert.Contains("SUBTOTAL", ws.Cell(9, 5).FormulaA1);
        Assert.True(ws.Cell(9, 6).IsEmpty());   // un porcentaje no se suma
    }

    [Fact]
    public void TiposExplicitos_GuardanNumerosFechasYTotales()
    {
        var cols = new List<ColumnaExcel>
        {
            new("Insumo"), new("Stock", TipoColumnaExcel.Decimal, true), new("Costo", TipoColumnaExcel.Moneda, true),
            new("Fecha", TipoColumnaExcel.Fecha)
        };
        var filas = new List<IReadOnlyList<object?>>
        {
            new object?[] { "DETERGENTE", 12.5m, 80m, new DateTime(2026, 11, 1) },
            new object?[] { "SUAVIZANTE", 3m, null, null },
        };

        var ws = Abrir(ExcelReporte.Construir("LAVIXA", "Inventario", "x", cols, filas, "#0b57d0"));

        Assert.Equal(12.5, ws.Cell(7, 2).GetDouble(), 3);
        Assert.Equal(new DateTime(2026, 11, 1), ws.Cell(7, 4).GetDateTime());
        Assert.True(ws.Cell(8, 3).IsEmpty());
        Assert.Contains("SUBTOTAL(109,B7:B8)", ws.Cell(9, 2).FormulaA1);
        Assert.Contains("SUBTOTAL(109,C7:C8)", ws.Cell(9, 3).FormulaA1);
    }

    [Fact]
    public void SinFilas_GeneraArchivoValidoConAviso()
    {
        var bytes = ExcelReporte.Construir("LAVIXA", "Vacío", "x",
            new List<ColumnaExcel> { new("A"), new("B", TipoColumnaExcel.Moneda, true) },
            new List<IReadOnlyList<object?>>());
        var ws = Abrir(bytes);
        Assert.Contains("Sin datos", ws.Cell(7, 1).GetString());
    }

    [Fact]
    public void ConDatos_AgregaHojaResumenPrimeroConIndicadoresYRanking()
    {
        var cols = new List<ColumnaExcel>
        {
            new("Cliente"), new("Estado"), new("Fecha", TipoColumnaExcel.Fecha), new("Total", TipoColumnaExcel.Moneda, true)
        };
        var filas = new List<IReadOnlyList<object?>>();
        var estados = new[] { "PENDIENTE", "ENTREGADO", "LISTO" };
        for (int i = 0; i < 30; i++)
            filas.Add(new object?[] { "CLIENTE " + (i % 7), estados[i % 3], new DateTime(2026, 9, 1).AddDays(i * 4), 10m + i });

        var bytes = ExcelReporte.Construir("LAVIXA", "Ventas", "Período", cols, filas, "#0f3d4c");
        var wb = new XLWorkbook(new MemoryStream(bytes));

        Assert.Equal("Resumen", wb.Worksheet(1).Name);
        Assert.Equal(2, wb.Worksheets.Count);
        var texto = string.Join(" | ", wb.Worksheet(1).CellsUsed().Select(c => c.GetString()));
        Assert.Contains("Indicadores clave", texto);
        Assert.Contains("Distribución por estado", texto);
        Assert.Contains("Top 7 por total", texto);
        Assert.Contains("Evolución por mes", texto);
    }

    [Fact]
    public void ArchivoGenerado_PasaLaValidacionEstructuralDeOpenXml()
    {
        var cols = new List<ColumnaExcel>
        {
            new("Cliente"), new("Estado"), new("Fecha", TipoColumnaExcel.FechaHora), new("Total", TipoColumnaExcel.Moneda, true),
            new("Cantidad", TipoColumnaExcel.Entero, true), new("Margen %", TipoColumnaExcel.Porcentaje)
        };
        var filas = new List<IReadOnlyList<object?>>();
        var estados = new[] { "PENDIENTE", "ENTREGADO" };
        for (int i = 0; i < 12; i++)
            filas.Add(new object?[] { "CLIENTE " + (i % 4), estados[i % 2], new DateTime(2026, 10, 1, 9, 30, 0).AddDays(i), 20m + i, i + 1, 12.5 });
        var bytes = ExcelReporte.Construir("LAVIXA", "Validación", "x", cols, filas, "#0b57d0");

        using var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        var errores = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc).Select(e => e.Description).ToList();
        Assert.True(errores.Count == 0, string.Join("; ", errores));
    }

    [Fact]
    public void Dashboard_GeneraUnaHojaValidaConTarjetasYTablas()
    {
        var secciones = new List<SeccionExcel>
        {
            new("Resultados del mes", new List<IndicadorExcel>
            {
                new("Ventas del mes", 1234.5m, TipoColumnaExcel.Moneda, null, "+12% vs mes anterior"),
                new("Pedidos", 40m, TipoColumnaExcel.Entero),
                new("Meta", null, TipoColumnaExcel.Texto, "35 / 120", "29% de la meta"),
                new("Margen", 35.5m, TipoColumnaExcel.Porcentaje),
                new("Extra", 1m, TipoColumnaExcel.Entero),
            }, null),
            new("Pagos", new List<IndicadorExcel>(), new TablaExcel(
                new List<ColumnaExcel> { new("Método"), new("Monto", TipoColumnaExcel.Moneda, true), new("% del total", TipoColumnaExcel.Porcentaje) },
                new List<IReadOnlyList<object?>>
                {
                    new object?[] { "Efectivo", 100m, 50m },
                    new object?[] { "Tarjeta", 100m, 50m },
                }, 1)),
        };
        var bytes = ExcelDashboard.Construir("LAVIXA", "Vista gerencial", "Al 01/11/2026", secciones, "#0f3d4c");

        using (var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(new MemoryStream(bytes), false))
        {
            var errores = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc).Select(e => e.Description).ToList();
            Assert.True(errores.Count == 0, string.Join("; ", errores));
        }
        var ws = new XLWorkbook(new MemoryStream(bytes)).Worksheet(1);
        var texto = string.Join(" | ", ws.CellsUsed().Select(c => c.GetString()));
        Assert.Contains("Resultados del mes", texto);
        Assert.Contains("35 / 120", texto);
        Assert.Contains("Efectivo", texto);
        Assert.Contains("TOTAL", texto);
    }
}
