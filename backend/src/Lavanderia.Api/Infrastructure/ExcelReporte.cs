using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace Lavanderia.Api.Infrastructure;

public enum TipoColumnaExcel { Texto, Entero, Decimal, Moneda, Porcentaje, Fecha, FechaHora }

/// <summary>Columna de un Excel: nombre, tipo (define formato y alineación) y si lleva total al pie.</summary>
public sealed record ColumnaExcel(string Nombre, TipoColumnaExcel Tipo = TipoColumnaExcel.Texto, bool Total = false);

/// <summary>
/// Construye un Excel (.xlsx) de verdad, listo para analizar: celdas con tipo (números, S/, fechas, %),
/// portada con negocio + título + período + cantidad de registros, cabecera con el color de la marca,
/// filas alternadas, fila de totales con fórmulas, autofiltro, encabezado congelado, y configuración
/// de impresión (A4, encabezado repetido, número de página). Reutilizable por cualquier reporte o lista.
/// </summary>
public static class ExcelReporte
{
    private static readonly XLColor Gris = XLColor.FromHtml("#64748b");
    private static readonly XLColor Banda = XLColor.FromHtml("#f4f7fb");
    private static readonly XLColor BordeSuave = XLColor.FromHtml("#e2e8f0");
    private static readonly XLColor BordeExt = XLColor.FromHtml("#b6c2d2");
    private static readonly XLColor TotalFondo = XLColor.FromHtml("#e8eef7");

    private const string FmtMoneda = "\"S/\" #,##0.00;[Red]-\"S/\" #,##0.00";
    private const string FmtEntero = "#,##0";
    private const string FmtDecimal = "#,##0.00##";
    private const string FmtPorcentaje = "0.0%";
    private const string FmtFecha = "dd/mm/yyyy";
    private const string FmtFechaHora = "dd/mm/yyyy hh:mm";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------------------------------------------------------------------------------
    // 1) Reportes del repositorio: filas como texto ("S/ 12.50", "12/03/2026 09:05", "8.5%")
    //    → se detecta el tipo de cada columna y se guardan valores reales.
    // ---------------------------------------------------------------------------------------
    public static byte[] Construir(string negocioNombre, string titulo, string subtitulo,
        IReadOnlyList<string> columnas, IReadOnlyList<Dictionary<string, string>> filas, string? colorMarca = null)
    {
        var defs = new List<ColumnaExcel>();
        var datos = new List<IReadOnlyList<object?>>();
        var tablaTexto = filas.Select(f => columnas.Select(c => f.TryGetValue(c, out var v) ? v : "").ToList()).ToList();

        for (int c = 0; c < columnas.Count; c++)
        {
            var valores = tablaTexto.Select(f => f[c]).ToList();
            defs.Add(InferirColumna(columnas[c], valores));
        }
        foreach (var fila in tablaTexto)
        {
            var celdas = new object?[columnas.Count];
            for (int c = 0; c < columnas.Count; c++) celdas[c] = ConvertirTexto(fila[c], defs[c].Tipo);
            datos.Add(celdas);
        }
        return Construir(negocioNombre, titulo, subtitulo, defs, datos, colorMarca);
    }

    // ---------------------------------------------------------------------------------------
    // 2) Construcción con tipos explícitos. Valores admitidos por celda: string, números,
    //    DateTime, bool o null. Porcentaje: número en puntos (12.5 = 12,5 %).
    // ---------------------------------------------------------------------------------------
    public static byte[] Construir(string negocioNombre, string titulo, string subtitulo,
        IReadOnlyList<ColumnaExcel> columnas, IReadOnlyList<IReadOnlyList<object?>> filas, string? colorMarca = null)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(NombreHojaSeguro(titulo));
        var nCols = Math.Max(1, columnas.Count);

        var principal = ParsearColor(colorMarca) ?? XLColor.FromHtml("#0f3d5e");
        var textoCab = Luminancia(principal) > 0.6 ? XLColor.FromHtml("#0f172a") : XLColor.White;
        ws.TabColor = principal;
        ws.ShowGridLines = false;

        // ---------- Portada ----------
        const int filaCab = 6;
        void Linea(int fila, string texto, double tamano, bool negrita, bool cursiva, XLColor color)
        {
            var cel = ws.Cell(fila, 1);
            cel.Value = texto;
            cel.Style.Font.FontSize = tamano;
            cel.Style.Font.Bold = negrita;
            cel.Style.Font.Italic = cursiva;
            cel.Style.Font.FontColor = color;
            cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            if (nCols > 1) ws.Range(fila, 1, fila, nCols).Merge();
        }
        Linea(1, negocioNombre, 17, true, false, principal);
        Linea(2, titulo, 13, true, false, XLColor.FromHtml("#0f172a"));
        Linea(3, subtitulo, 9.5, false, true, Gris);
        Linea(4, $"Registros: {filas.Count:N0}", 9.5, true, false, Gris);
        ws.Row(1).Height = 26;
        // Línea de acento bajo la portada.
        ws.Range(5, 1, 5, nCols).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        ws.Range(5, 1, 5, nCols).Style.Border.BottomBorderColor = principal;
        ws.Row(5).Height = 6;

        // ---------- Cabecera ----------
        for (int c = 0; c < columnas.Count; c++)
        {
            var cell = ws.Cell(filaCab, c + 1);
            cell.Value = columnas[c].Nombre;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = textoCab;
            cell.Style.Fill.BackgroundColor = principal;
            cell.Style.Alignment.Horizontal = EsNumerica(columnas[c].Tipo)
                ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = true;
        }
        ws.Row(filaCab).Height = 24;

        // ---------- Datos ----------
        int primera = filaCab + 1;
        if (filas.Count == 0)
        {
            ws.Cell(primera, 1).Value = "Sin datos para el período seleccionado.";
            if (nCols > 1) ws.Range(primera, 1, primera, nCols).Merge();
            ws.Cell(primera, 1).Style.Font.Italic = true;
            ws.Cell(primera, 1).Style.Font.FontColor = Gris;
            ws.Cell(primera, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Row(primera).Height = 22;
        }
        else
        {
            for (int f = 0; f < filas.Count; f++)
            {
                int r = primera + f;
                for (int c = 0; c < columnas.Count; c++)
                    EscribirCelda(ws.Cell(r, c + 1), c < filas[f].Count ? filas[f][c] : null, columnas[c].Tipo);
                if (f % 2 == 1)
                    ws.Range(r, 1, r, nCols).Style.Fill.BackgroundColor = Banda;
            }

            for (int c = 0; c < columnas.Count; c++)
            {
                var rango = ws.Range(primera, c + 1, primera + filas.Count - 1, c + 1);
                rango.Style.NumberFormat.Format = FormatoDe(columnas[c].Tipo);
                rango.Style.Alignment.Horizontal = columnas[c].Tipo switch
                {
                    TipoColumnaExcel.Texto => XLAlignmentHorizontalValues.Left,
                    TipoColumnaExcel.Fecha or TipoColumnaExcel.FechaHora => XLAlignmentHorizontalValues.Center,
                    _ => XLAlignmentHorizontalValues.Right
                };
                if (columnas[c].Tipo == TipoColumnaExcel.Texto) rango.Style.Alignment.WrapText = true;
                // Un poco de aire a los lados para que el texto no choque con el borde ni con la columna vecina.
                if (columnas[c].Tipo is not (TipoColumnaExcel.Fecha or TipoColumnaExcel.FechaHora))
                    rango.Style.Alignment.Indent = 1;
            }
        }

        // ---------- Totales (con fórmulas, para que sigan vivos si filtran u ordenan) ----------
        int ultimaDato = filas.Count == 0 ? primera : primera + filas.Count - 1;
        int ultima = ultimaDato;
        bool hayTotales = filas.Count > 0 && columnas.Any(c => c.Total);
        if (hayTotales)
        {
            int filaTotal = ultimaDato + 1;
            ultima = filaTotal;
            var fila = ws.Range(filaTotal, 1, filaTotal, nCols);
            fila.Style.Font.Bold = true;
            fila.Style.Fill.BackgroundColor = TotalFondo;
            fila.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            fila.Style.Border.TopBorderColor = principal;
            for (int c = 0; c < columnas.Count; c++)
            {
                if (!columnas[c].Total) continue;
                var letra = ws.Column(c + 1).ColumnLetter();
                // SUBTOTAL(109) ignora las filas ocultas por el filtro.
                var cel = ws.Cell(filaTotal, c + 1);
                cel.FormulaA1 = $"SUBTOTAL(109,{letra}{primera}:{letra}{ultimaDato})";
                cel.Style.NumberFormat.Format = FormatoDe(columnas[c].Tipo);
                cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }
            if (!columnas[0].Total) ws.Cell(filaTotal, 1).Value = "TOTAL";
            ws.Row(filaTotal).Height = 21;
        }

        // ---------- Bordes + estructura ----------
        var tabla = ws.Range(filaCab, 1, ultima, nCols);
        tabla.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tabla.Style.Border.OutsideBorderColor = BordeExt;
        tabla.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tabla.Style.Border.InsideBorderColor = BordeSuave;
        tabla.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        if (filas.Count > 0)
            ws.Range(filaCab, 1, ultimaDato, nCols).SetAutoFilter();
        ws.SheetView.FreezeRows(filaCab);

        // ---------- Ancho de columnas (con topes legibles) ----------
        for (int c = 1; c <= nCols; c++)
        {
            var col = ws.Column(c);
            col.AdjustToContents(filaCab, ultima);
            // El encabezado va en negrita y con el botón del autofiltro: se le da ancho propio para que no se corte.
            var minimoCab = columnas.Count >= c ? columnas[c - 1].Nombre.Length * 1.2 + 6 : 12;
            col.Width = Math.Clamp(Math.Max(col.Width + 4, minimoCab), 13, 46);
        }

        // ---------- Impresión ----------
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = nCols > 6 ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.SetRowsToRepeatAtTop(filaCab, filaCab);
        ws.PageSetup.Margins.Left = ws.PageSetup.Margins.Right = 0.4;
        ws.PageSetup.Margins.Top = 0.5; ws.PageSetup.Margins.Bottom = 0.6;
        ws.PageSetup.Footer.Left.AddText($"{negocioNombre} · {titulo}");
        var pie = ws.PageSetup.Footer.Right;
        pie.AddText("Página ");
        pie.AddText(XLHFPredefinedText.PageNumber);
        pie.AddText(" de ");
        pie.AddText(XLHFPredefinedText.NumberOfPages);

        // Hoja "Resumen": tarjetas, distribución, ranking y evolución (queda como primera pestaña).
        ExcelResumen.Agregar(wb, negocioNombre, titulo, subtitulo, columnas, filas, principal);

        wb.Properties.Title = titulo;
        wb.Properties.Author = negocioNombre;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ===== Celdas =====

    internal static void EscribirCelda(IXLCell cel, object? valor, TipoColumnaExcel tipo)
    {
        switch (valor)
        {
            case null: return;
            case bool b: cel.Value = b ? "Sí" : "No"; return;
            case DateTime dt: cel.Value = dt; return;
            case string s:
                if (string.IsNullOrWhiteSpace(s)) return;
                // Texto en una columna numérica/fecha (ej. "—"): se deja como texto.
                cel.Value = s; return;
            default:
                if (valor is IConvertible conv && TryDecimal(conv, out var d))
                {
                    cel.Value = tipo == TipoColumnaExcel.Porcentaje ? d / 100m : d;
                    return;
                }
                cel.Value = valor.ToString() ?? "";
                return;
        }
    }

    private static bool TryDecimal(IConvertible conv, out decimal d)
    {
        try { d = conv.ToDecimal(Inv); return true; }
        catch { d = 0; return false; }
    }

    internal static string FormatoDe(TipoColumnaExcel t) => t switch
    {
        TipoColumnaExcel.Moneda => FmtMoneda,
        TipoColumnaExcel.Entero => FmtEntero,
        TipoColumnaExcel.Decimal => FmtDecimal,
        TipoColumnaExcel.Porcentaje => FmtPorcentaje,
        TipoColumnaExcel.Fecha => FmtFecha,
        TipoColumnaExcel.FechaHora => FmtFechaHora,
        _ => "@"
    };

    internal static bool EsNumerica(TipoColumnaExcel t) =>
        t is TipoColumnaExcel.Entero or TipoColumnaExcel.Decimal or TipoColumnaExcel.Moneda or TipoColumnaExcel.Porcentaje;

    // ===== Detección de tipos para reportes en texto =====

    private static readonly Regex ReMoneda = new(@"^\s*-?\s*S/\s*-?\s*[\d.,]+\s*$", RegexOptions.Compiled);
    private static readonly Regex RePorc = new(@"^\s*-?[\d.,]+\s*%\s*$", RegexOptions.Compiled);
    private static readonly Regex ReFecha = new(@"^\d{2}/\d{2}/\d{4}$", RegexOptions.Compiled);
    private static readonly Regex ReFechaHora = new(@"^\d{2}/\d{2}/\d{4} \d{2}:\d{2}(:\d{2})?$", RegexOptions.Compiled);
    private static readonly Regex ReNumero = new(@"^\s*-?[\d.,]+\s*$", RegexOptions.Compiled);

    // Columnas que parecen números pero son identificadores: nunca se convierten ni se suman.
    private static readonly Regex ReIdentificador = new(@"(^n°|^nº|^nro|número|numero|celular|teléfono|telefono|dni|ruc|serie|código|codigo|documento|^id$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // Columnas de cantidades que sí tiene sentido sumar.
    private static readonly Regex ReSumable = new(@"(cantidad|vendid|n° de pedidos|movimientos|pedidos|prendas|visitas|items|ítems|kg)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // Montos que NO se suman (promedios, precios y costos unitarios).
    private static readonly Regex ReNoSumar = new(@"(promedio|unit|precio|%|caja final|saldo)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static ColumnaExcel InferirColumna(string nombre, List<string> valores)
    {
        var llenos = valores.Where(v => !string.IsNullOrWhiteSpace(v) && v.Trim() != "—" && v.Trim() != "-").ToList();
        if (llenos.Count == 0) return new ColumnaExcel(nombre);

        if (llenos.All(v => ReMoneda.IsMatch(v)))
            return new ColumnaExcel(nombre, TipoColumnaExcel.Moneda, !ReNoSumar.IsMatch(nombre));
        if (llenos.All(v => RePorc.IsMatch(v)))
            return new ColumnaExcel(nombre, TipoColumnaExcel.Porcentaje);
        if (llenos.All(v => ReFechaHora.IsMatch(v.Trim())))
            return new ColumnaExcel(nombre, TipoColumnaExcel.FechaHora);
        if (llenos.All(v => ReFecha.IsMatch(v.Trim())))
            return new ColumnaExcel(nombre, TipoColumnaExcel.Fecha);
        if (!ReIdentificador.IsMatch(nombre) && llenos.All(v => ReNumero.IsMatch(v) && TryNumero(v, out _)))
        {
            bool entero = llenos.All(v => TryNumero(v, out var n) && n == decimal.Truncate(n));
            return new ColumnaExcel(nombre, entero ? TipoColumnaExcel.Entero : TipoColumnaExcel.Decimal,
                ReSumable.IsMatch(nombre) && !ReNoSumar.IsMatch(nombre));
        }
        return new ColumnaExcel(nombre);
    }

    private static object? ConvertirTexto(string? texto, TipoColumnaExcel tipo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        switch (tipo)
        {
            case TipoColumnaExcel.Moneda:
                return TryNumero(t.Replace("S/", "", StringComparison.OrdinalIgnoreCase).Replace(" ", ""), out var m) ? m : t;
            case TipoColumnaExcel.Porcentaje:
                return TryNumero(t.Replace("%", "").Trim(), out var p) ? p : t;
            case TipoColumnaExcel.Entero:
            case TipoColumnaExcel.Decimal:
                return TryNumero(t, out var n) ? n : t;
            case TipoColumnaExcel.Fecha:
                return DateTime.TryParseExact(t, "dd/MM/yyyy", Inv, DateTimeStyles.None, out var f) ? f : t;
            case TipoColumnaExcel.FechaHora:
                return DateTime.TryParseExact(t, new[] { "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss" }, Inv, DateTimeStyles.None, out var fh) ? fh : t;
            default:
                return texto;
        }
    }

    /// <summary>Acepta "1,234.50", "1.234,50", "12,5" y "12.5".</summary>
    private static bool TryNumero(string texto, out decimal valor)
    {
        var s = texto.Trim().Replace(" ", "");
        int coma = s.LastIndexOf(','), punto = s.LastIndexOf('.');
        if (coma >= 0 && punto >= 0)
            s = coma > punto ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        else if (coma >= 0)
            s = Regex.IsMatch(s, @"^-?\d{1,3}(,\d{3})+$") ? s.Replace(",", "") : s.Replace(',', '.');
        return decimal.TryParse(s, NumberStyles.Number | NumberStyles.AllowLeadingSign, Inv, out valor);
    }

    // ===== Color =====

    internal static XLColor? ParsearColor(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        try { return XLColor.FromHtml(html.Trim()); } catch { return null; }
    }

    internal static double Luminancia(XLColor c) =>
        (0.299 * c.Color.R + 0.587 * c.Color.G + 0.114 * c.Color.B) / 255.0;

    private static string NombreHojaSeguro(string titulo)
    {
        var limpio = new string(titulo.Where(ch => !"\\/*?:[]".Contains(ch)).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(limpio)) limpio = "Reporte";
        return limpio.Length > 31 ? limpio[..31] : limpio;
    }
}
