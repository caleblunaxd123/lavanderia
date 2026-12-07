using Lavanderia.Api.Infrastructure;
namespace Lavanderia.Api.Tests;

public static class PanelMuestra
{
    public static PanelDatos Datos(bool finanzas = true)
    {
        var rnd = new Random(7);
        var ventas = Enumerable.Range(0, 30).Select(i => ($"{(i % 28) + 1:00}/10", (decimal)(rnd.Next(80, 900)))).ToList();
        return new PanelDatos("Panel principal", "Buenas tardes, Soporte", "x", "Domingo, 1 de noviembre", "01:34 p. m.", finanzas,
            0, 61, 0, 0, 0,
            new List<StatPanel> {
                new("Órdenes hoy", 12, TipoColumnaExcel.Entero, "↑ +20% vs ayer", 1),
                new("Ventas del día", 845.5m, TipoColumnaExcel.Moneda, "↓ -8% vs ayer", -1),
                new("Clientes", 513, TipoColumnaExcel.Entero, "12 nuevos este mes", 0),
                new("Pendientes", 9, TipoColumnaExcel.Entero, "4 en proceso · 3 listos", 0) },
            new List<OrdenPanel> {
                new("#488", "ESTEBAN MENDOZA", "SABANAS POLAR", "Ingresado", 12m),
                new("#487", "KATY LOPEZ", "EDREDÓN DOBLE QUEEN", "En proceso", 35m),
                new("#486", "MARIO RUIZ", "TERNO COMPLETO", "Listo", 20m),
                new("#485", "ANA PAZ", "LAVADO AL AGUA POR KILO", "Entregado", 52.5m),
                new("#484", "CARLOS D", "ZAPATILLAS CLARAS", "Anulado", 14m) },
            30, ventas,
            new List<ServicioPanel> { new("LAVADO AL AGUA POR KILO", 120, 420m), new("EDREDÓN DOBLE QUEEN", 14, 490m), new("TERNO COMPLETO", 20, 400m), new("SABANAS POLAR", 11, 132m), new("OTROS", 5, 50m) },
            new List<ParPanel> { new("Ventas hoy", 845.5m, TipoColumnaExcel.Moneda, null), new("Cobrado hoy", 600m, TipoColumnaExcel.Moneda, null), new("Caja esperada", 300m, TipoColumnaExcel.Moneda, null), new("Meta", null, TipoColumnaExcel.Texto, "35 / 120") },
            new List<AlertaPanel> { new("45 días sin recoger", "Hay pedidos listos que superan el plazo de custodia.", "critica"), new("Caja sin cerrar", "1 turno de hoy sin cierre.", "advertencia"), new("Cumpleaños", "2 clientes cumplen años esta semana.", "informativa") },
            new List<AreaPanel> { new("Recepción", 9), new("Lavado", 5), new("Secado", 3), new("Planchado", 7) },
            35, 120,
            new List<SlaPanel> { new("Recepción", 30, 22, 100), new("Lavado", 90, 130, 80) },
            new List<EstadoPanel> { new("Ingresado", 9), new("En proceso", 4), new("Listo", 3), new("Entregado", 61) });
    }
}

public class ExcelPanelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Panel_GeneraArchivoValidoConGraficosYSeccionesDeLaWeb(bool finanzas)
    {
        var bytes = ExcelPanel.Construir("Lavixa", PanelMuestra.Datos(finanzas), "#053465");

        using (var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(new MemoryStream(bytes), false))
        {
            var errores = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc).Select(e => e.Description).ToList();
            Assert.True(errores.Count == 0, string.Join("; ", errores));
        }
        var ws = new ClosedXML.Excel.XLWorkbook(new MemoryStream(bytes)).Worksheet(1);
        var texto = string.Join(" | ", ws.CellsUsed().Select(c => c.GetString()));
        foreach (var esperado in new[] { "Buenas tardes, Soporte", "Órdenes recientes", "Servicios más solicitados", "Resumen del día",
                     "Atención hoy", "Flujo por áreas", "Meta de pedidos del mes", "Tiempo promedio por área", "35 / 120" })
            Assert.Contains(esperado, texto);
        // Con finanzas: curva de ventas + dona (2 imágenes); sin finanzas: solo la dona de unidades.
        Assert.Equal(finanzas ? 2 : 1, ws.Pictures.Count);
    }
}
