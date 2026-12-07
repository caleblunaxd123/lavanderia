using ClosedXML.Excel;
using Lavanderia.Api.Infrastructure;

namespace Lavanderia.Api.Tests;

/// <summary>Reporte general: ingresos desglosados por medio de pago y evolución con TODOS los días del mes.</summary>
public class ResumenMediosPagoTests
{
    [Fact]
    public void ReporteGeneral_ResumenListaTodosLosDiasYAgrupaIngresosPorMedioDePago()
    {
        var columnas = new List<string> { "Día", "Ingresos", "Efectivo", "Yape", "Plin", "Transferencia", "Tarjeta / POS", "Otros medios", "Gastos", "Utilidad neta" };
        var filas = new List<Dictionary<string, string>>();
        for (int d = 30; d >= 1; d--)   // el reporte llega ordenado del más reciente al más antiguo
            filas.Add(new Dictionary<string, string>
            {
                ["Día"] = $"{d:00}/09/2026", ["Ingresos"] = "S/ 100.00", ["Efectivo"] = "S/ 40.00", ["Yape"] = "S/ 50.00", ["Plin"] = "S/ 10.00",
                ["Transferencia"] = "S/ 0.00", ["Tarjeta / POS"] = "S/ 0.00", ["Otros medios"] = "S/ 0.00", ["Gastos"] = "S/ 10.00", ["Utilidad neta"] = "S/ 90.00"
            });

        var bytes = ExcelReporte.Construir("LAVIXA", "Reporte General", "Período", columnas, filas);
        var wb = new XLWorkbook(new MemoryStream(bytes));
        var resumen = wb.Worksheet("Resumen");
        var textos = resumen.CellsUsed().Select(c => c.GetString()).ToList();

        Assert.Contains("Ingresos por medio de pago", textos);
        // Solo los medios con movimiento (los de S/ 0.00 no ensucian la tabla)
        Assert.Contains("Yape", textos);
        Assert.Contains("Efectivo", textos);
        Assert.Contains("Plin", textos);
        Assert.DoesNotContain("Transferencia", textos);
        // Evolución por día completa: del 01/09 al 30/09 (antes se cortaba en el 07)
        Assert.Contains(textos, t => t.StartsWith("01/09/2026"));
        Assert.Contains(textos, t => t.StartsWith("30/09/2026"));
        Assert.Equal(30, textos.Count(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{2}/09/2026 \(")));

        // Los medios de pago no se repiten como tarjetas de indicadores
        var tarjetas = textos.Where(t => t.EndsWith("(total)")).ToList();
        Assert.DoesNotContain(tarjetas, t => t.StartsWith("Yape") || t.StartsWith("Efectivo"));

        // La hoja de datos conserva el desglose por día
        var datos = wb.Worksheets.Last();
        Assert.Equal("Yape", datos.Cell(6, 4).GetString());
        Assert.Equal(50.0, datos.Cell(7, 4).GetDouble(), 2);
    }
}
