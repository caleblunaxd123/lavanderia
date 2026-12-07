using Lavanderia.Api.Infrastructure;
namespace Lavanderia.Api.Tests;

public static class GerencialMuestra
{
    public static GerencialDatos Datos() => new("Domingo, 1 de noviembre",
        new List<StatPanel> {
            new("Ventas del mes", 12345.5m, TipoColumnaExcel.Moneda, "▲ +12% vs mes anterior", 1),
            new("Utilidad del mes", 4200m, TipoColumnaExcel.Moneda, "Margen 34% · gastos S/ 8,100", 0),
            new("Ticket promedio", 38.2m, TipoColumnaExcel.Moneda, "320 pedidos este mes", 0),
            new("Por cobrar", 540m, TipoColumnaExcel.Moneda, "95% cobrado del mes", -1) },
        Enumerable.Range(0, 14).Select(i => ($"{(i + 19) % 31 + 1:00}/10", 250m + (i * 53) % 400)).ToList(),
        new List<(string, decimal)> { ("Efectivo", 7200m), ("Digital (Yape / Plin)", 4100m), ("Tarjeta", 900m) },
        new List<(string, int)> { ("Pendientes", 9), ("En proceso", 4), ("Listos sin recoger", 3) },
        new List<ServicioPanel> { new("LAVADO AL AGUA POR KILO", 120, 4200m), new("EDREDÓN DOBLE QUEEN", 14, 490m), new("TERNO COMPLETO", 20, 400m) },
        new List<ParPanel> { new("Ventas hoy", 845.5m, TipoColumnaExcel.Moneda, null), new("Cobrado hoy", 600m, TipoColumnaExcel.Moneda, null),
            new("Caja esperada (efectivo)", 300m, TipoColumnaExcel.Moneda, null), new("Entregados hoy", 5m, TipoColumnaExcel.Entero, null) },
        new List<AlertaPanel> { new("2 comprobantes pendientes de envío", "", "advertencia"), new("5 insumos bajo stock mínimo", "", "informativa") },
        new List<SlaGerencial> { new("Recepción", 30, 22, 100, "En meta"), new("Lavado", 90, 130, 80, "+44% sobre meta") },
        new List<EstancadoGerencial> { new("#471", "ANA PAZ", "Lavado", 2400) });
}

public class ExcelGerencialTests
{
    [Fact]
    public void Gerencial_GeneraArchivoValido()
    {
        var bytes = ExcelPanel.ConstruirGerencial("Lavixa", GerencialMuestra.Datos(), "#053465");
        using var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(new MemoryStream(bytes), false);
        var errores = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc).Select(e => e.Description).ToList();
        Assert.True(errores.Count == 0, string.Join("; ", errores));
        var ws = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes)).Worksheet(1);
        var texto = string.Join(" | ", ws.CellsUsed().Select(c => c.GetString()));
        foreach (var esperado in new[] { "Vista gerencial", "¿Cómo nos pagan? (mes)", "Pedidos en operación", "Servicios que más facturan (mes)", "Alertas", "Pedidos estancados ahora" })
            Assert.Contains(esperado, texto);
        Assert.Equal(2, ws.Pictures.Count);
    }
}
