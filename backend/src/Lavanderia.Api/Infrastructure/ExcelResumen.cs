using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace Lavanderia.Api.Infrastructure;

/// <summary>
/// Hoja "Resumen" del Excel: tarjetas con los totales, distribución por categorías, ranking (Top 10)
/// y evolución en el tiempo, con barras dentro de las celdas. Se arma sola a partir de las columnas
/// y tipos del reporte, así que sirve para cualquier lista o reporte.
/// </summary>
internal static class ExcelResumen
{
    private static readonly XLColor Gris = XLColor.FromHtml("#64748b");
    private static readonly XLColor Banda = XLColor.FromHtml("#f4f7fb");
    private static readonly XLColor BordeSuave = XLColor.FromHtml("#e2e8f0");
    private static readonly XLColor Oscuro = XLColor.FromHtml("#0f172a");
    private static readonly Regex ReNoCategoria = new(@"(descrip|nota|motivo|observ|direcc|celular|tel[eé]fono|nombre|cliente|insumo|servicio|^n°|^nº|número|numero)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // Columnas de ingresos desglosados por medio de pago: se resumen aparte en "Ingresos por medio de pago".
    private static readonly Regex ReMedioPago = new(@"^(efectivo|yape|plin|transferencia|tarjeta|pos|otros)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ReEtiqueta = new(@"(cliente|servicio|insumo|producto|nombre|trabajador|responsable|categor)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly CultureInfo Es = new("es-PE");

    private const string FmtMoneda = "\"S/\" #,##0.00;[Red]-\"S/\" #,##0.00";
    private const string FmtEntero = "#,##0";
    private const string FmtDecimal = "#,##0.00##";

    public static void Agregar(XLWorkbook wb, string negocio, string titulo, string subtitulo,
        IReadOnlyList<ColumnaExcel> columnas, IReadOnlyList<IReadOnlyList<object?>> filas, XLColor principal)
    {
        if (filas.Count == 0) return;

        var ws = wb.Worksheets.Add("Resumen", 1);
        ws.TabColor = principal;
        ws.ShowGridLines = false;
        for (int c = 1; c <= 8; c++) ws.Column(c).Width = 17;
        ws.Column(9).Width = 3;

        var suave = Mezclar(principal, 0.55);

        // ---------- Portada ----------
        Texto(ws, 1, negocio, 17, true, principal);
        Texto(ws, 2, $"Resumen · {titulo}", 13, true, Oscuro);
        Texto(ws, 3, subtitulo, 9.5, false, Gris, cursiva: true);
        ws.Row(1).Height = 26;
        ws.Range(4, 1, 4, 8).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        ws.Range(4, 1, 4, 8).Style.Border.BottomBorderColor = principal;
        ws.Row(4).Height = 6;

        // ---------- Columnas relevantes ----------
        var metricas = columnas.Select((c, i) => (c, i)).Where(x => x.c.Total).ToList();
        var medios = metricas.Where(x => x.c.Tipo == TipoColumnaExcel.Moneda && ReMedioPago.IsMatch(x.c.Nombre)).ToList();
        bool hayMedios = medios.Count >= 2;
        if (hayMedios) metricas = metricas.Where(x => !medios.Contains(x)).ToList();   // salen en su propia sección
        var metrica = metricas.FirstOrDefault(x => x.c.Tipo == TipoColumnaExcel.Moneda);
        if (metrica.c is null) metrica = metricas.FirstOrDefault();
        int idxEtiqueta = IndiceEtiqueta(columnas);
        int idxFecha = columnas.ToList().FindIndex(c => c.Tipo is TipoColumnaExcel.Fecha or TipoColumnaExcel.FechaHora);

        // ---------- Tarjetas ----------
        var tarjetas = new List<(string etiqueta, double valor, string formato)>
        {
            ("Registros", filas.Count, FmtEntero)
        };
        foreach (var (c, i) in metricas.Take(5))
        {
            var suma = filas.Sum(f => Num(f, i) ?? 0);
            tarjetas.Add(($"{c.Nombre} (total)", (double)suma, FormatoTarjeta(c.Tipo)));
        }
        if (metrica.c is not null)
        {
            var vals = filas.Select(f => Num(f, metrica.i)).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            if (vals.Count > 0)
            {
                tarjetas.Add(($"{metrica.c.Nombre} promedio", (double)vals.Average(), FormatoTarjeta(metrica.c.Tipo)));
                tarjetas.Add(($"{metrica.c.Nombre} máximo", (double)vals.Max(), FormatoTarjeta(metrica.c.Tipo)));
            }
        }
        int fila = 6;
        Seccion(ws, ref fila, "Indicadores clave", principal);
        for (int t = 0; t < Math.Min(8, tarjetas.Count); t++)
        {
            int col = 1 + (t % 4) * 2;
            int f0 = fila + (t / 4) * 4;
            Tarjeta(ws, f0, col, tarjetas[t].etiqueta, tarjetas[t].valor, tarjetas[t].formato, principal);
        }
        fila += (Math.Min(8, tarjetas.Count) > 4 ? 8 : 4);

        // ---------- Ingresos por medio de pago ----------
        if (hayMedios)
        {
            var sumas = medios.Select(m => (nombre: m.c.Nombre, total: filas.Sum(f => Num(f, m.i) ?? 0)))
                .Where(x => x.total > 0).OrderByDescending(x => x.total).ToList();
            var totalMedios = sumas.Sum(x => x.total);
            if (sumas.Count > 0 && totalMedios > 0)
            {
                Seccion(ws, ref fila, "Ingresos por medio de pago", principal);
                Tabla(ws, ref fila, new[] { "Medio de pago", "Monto", "% del total" },
                    sumas.Select(x => new object?[] { x.nombre, x.total, (double)(x.total / totalMedios) }).ToList(),
                    TipoColumnaExcel.Moneda, principal, suave, columnaBarra: 1);
            }
        }

        // ---------- Distribución por categorías (máx. 2 columnas) ----------
        var categorias = new List<int>();
        for (int c = 0; c < columnas.Count && categorias.Count < 2; c++)
        {
            if (columnas[c].Tipo != TipoColumnaExcel.Texto || ReNoCategoria.IsMatch(columnas[c].Nombre)) continue;
            var distintos = filas.Select(f => Cad(f, c)).Where(s => s.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).Count();
            if (distintos >= 2 && distintos <= 12 && distintos < filas.Count) categorias.Add(c);
        }
        foreach (var c in categorias)
        {
            var grupos = filas.GroupBy(f => Cad(f, c) is { Length: > 0 } s ? s : "(sin dato)", StringComparer.CurrentCultureIgnoreCase)
                .Select(g => (clave: g.Key, n: g.Count(), suma: metrica.c is null ? 0m : g.Sum(f => Num(f, metrica.i) ?? 0)))
                .OrderByDescending(g => metrica.c is null ? g.n : (double)g.suma).ToList();
            Seccion(ws, ref fila, $"Distribución por {columnas[c].Nombre.ToLowerInvariant()}", principal);
            var cabs = metrica.c is null
                ? new[] { columnas[c].Nombre, "Registros", "% del total" }
                : new[] { columnas[c].Nombre, "Registros", "% del total", metrica.c.Nombre };
            Tabla(ws, ref fila, cabs, grupos.Select(g => metrica.c is null
                ? new object?[] { g.clave, g.n, (double)g.n / filas.Count }
                : new object?[] { g.clave, g.n, (double)g.n / filas.Count, g.suma }).ToList(),
                metrica.c?.Tipo, principal, suave, columnaBarra: metrica.c is null ? 1 : 3);
        }

        // ---------- Top 10 ----------
        if (metrica.c is not null && idxEtiqueta >= 0 && filas.Count >= 2)
        {
            var total = filas.Sum(f => Num(f, metrica.i) ?? 0);
            var top = filas.Select(f => (etiqueta: Cad(f, idxEtiqueta), valor: Num(f, metrica.i) ?? 0))
                .Where(x => x.etiqueta.Length > 0)
                .GroupBy(x => x.etiqueta, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => (etiqueta: g.Key, valor: g.Sum(x => x.valor)))
                .OrderByDescending(x => x.valor).Take(10).ToList();
            if (top.Count >= 2)
            {
                Seccion(ws, ref fila, $"Top {top.Count} por {metrica.c.Nombre.ToLowerInvariant()}", principal);
                Tabla(ws, ref fila, new[] { columnas[idxEtiqueta].Nombre, metrica.c.Nombre, "% del total" },
                    top.Select(x => new object?[] { x.etiqueta, x.valor, total == 0 ? 0.0 : (double)(x.valor / total) }).ToList(),
                    metrica.c.Tipo, principal, suave, columnaBarra: 1);
            }
        }

        // ---------- Evolución en el tiempo ----------
        if (idxFecha >= 0)
        {
            var fechas = filas.Select(f => Fecha(f, idxFecha)).Where(d => d.HasValue).Select(d => d!.Value).ToList();
            if (fechas.Count >= 2)
            {
                bool porMes = (fechas.Max() - fechas.Min()).TotalDays > 62;
                var grupos = filas.Select(f => (fecha: Fecha(f, idxFecha), valor: metrica.c is null ? 0m : Num(f, metrica.i) ?? 0))
                    .Where(x => x.fecha.HasValue)
                    .GroupBy(x => porMes ? new DateTime(x.fecha!.Value.Year, x.fecha.Value.Month, 1) : x.fecha!.Value.Date)
                    .OrderBy(g => g.Key).TakeLast(porMes ? 24 : 62)
                    .Select(g => (clave: g.Key, n: g.Count(), suma: g.Sum(x => x.valor))).ToList();
                if (grupos.Count >= 2)
                {
                    Seccion(ws, ref fila, porMes ? "Evolución por mes" : "Evolución por día", principal);
                    var cabs = metrica.c is null
                        ? new[] { porMes ? "Mes" : "Día", "Registros", "% del total" }
                        : new[] { porMes ? "Mes" : "Día", "Registros", "% del total", metrica.c.Nombre };
                    Tabla(ws, ref fila, cabs, grupos.Select(g =>
                        {
                            var etq = porMes ? Es.TextInfo.ToTitleCase(g.clave.ToString("MMMM yyyy", Es)) : g.clave.ToString("dd/MM/yyyy (ddd)", Es);
                            return metrica.c is null
                                ? new object?[] { etq, g.n, (double)g.n / filas.Count }
                                : new object?[] { etq, g.n, (double)g.n / filas.Count, g.suma };
                        }).ToList(),
                        metrica.c?.Tipo, principal, suave, columnaBarra: metrica.c is null ? 1 : 3);
                }
            }
        }

        // ---------- Impresión ----------
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.Left = ws.PageSetup.Margins.Right = 0.4;
        ws.SheetView.ZoomScale = 100;
        ws.SetTabActive();
    }

    // ===== Bloques =====

    private static void Texto(IXLWorksheet ws, int fila, string texto, double tamano, bool negrita, XLColor color, bool cursiva = false)
    {
        var rango = ws.Range(fila, 1, fila, 8);
        rango.Merge();
        var cel = ws.Cell(fila, 1);
        cel.Value = texto;
        cel.Style.Font.FontSize = tamano;
        cel.Style.Font.Bold = negrita;
        cel.Style.Font.Italic = cursiva;
        cel.Style.Font.FontColor = color;
        cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
    }

    private static void Seccion(IXLWorksheet ws, ref int fila, string texto, XLColor principal)
    {
        var rango = ws.Range(fila, 1, fila, 8);
        rango.Merge();
        var cel = ws.Cell(fila, 1);
        cel.Value = texto;
        cel.Style.Font.Bold = true;
        cel.Style.Font.FontSize = 12;
        cel.Style.Font.FontColor = principal;
        cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        rango.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        rango.Style.Border.BottomBorderColor = BordeSuave;
        ws.Row(fila).Height = 22;
        fila++;
        ws.Row(fila).Height = 6;
        fila++;
    }

    private static void Tarjeta(IXLWorksheet ws, int fila, int col, string etiqueta, double valor, string formato, XLColor principal)
    {
        var lbl = ws.Range(fila, col, fila, col + 1);
        lbl.Merge();
        ws.Cell(fila, col).Value = etiqueta;
        lbl.Style.Font.FontSize = 9;
        lbl.Style.Font.FontColor = Gris;
        lbl.Style.Font.Bold = true;
        lbl.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        lbl.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        lbl.Style.Alignment.Indent = 1;
        lbl.Style.Alignment.WrapText = true;
        ws.Row(fila).Height = 26;

        var val = ws.Range(fila + 1, col, fila + 2, col + 1);
        val.Merge();
        ws.Cell(fila + 1, col).Value = valor;
        val.Style.NumberFormat.Format = formato;
        val.Style.Font.FontSize = 20;
        val.Style.Font.Bold = true;
        val.Style.Font.FontColor = Oscuro;
        val.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        val.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        val.Style.Alignment.Indent = 1;

        var caja = ws.Range(fila, col, fila + 2, col + 1);
        caja.Style.Fill.BackgroundColor = Banda;
        caja.Style.Border.TopBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.TopBorderColor = principal;
        caja.Style.Border.LeftBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.LeftBorderColor = XLColor.White;
        caja.Style.Border.RightBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.RightBorderColor = XLColor.White;
        ws.Row(fila + 1).Height = 20;
        ws.Row(fila + 2).Height = 20;
    }

    /// <summary>
    /// Tabla compacta: etiqueta (A:B combinadas) + hasta 3 valores (C, D, E). Con barras de datos en la columna indicada.
    /// </summary>
    private static void Tabla(IXLWorksheet ws, ref int fila, string[] cabeceras, List<object?[]> datos,
        TipoColumnaExcel? tipoMetrica, XLColor principal, XLColor colorBarra, int columnaBarra)
    {
        int nCol = cabeceras.Length;
        // Cabecera
        for (int c = 0; c < nCol; c++)
        {
            int colHoja = c == 0 ? 1 : c + 2;   // etiqueta ocupa A:B; valores en C, D, E
            var cel = ws.Cell(fila, colHoja);
            cel.Value = cabeceras[c];
            cel.Style.Font.Bold = true;
            cel.Style.Font.FontColor = XLColor.White;
            cel.Style.Fill.BackgroundColor = principal;
            cel.Style.Alignment.Horizontal = c == 0 ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Right;
            cel.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cel.Style.Alignment.Indent = 1;
            cel.Style.Alignment.WrapText = true;
        }
        ws.Range(fila, 1, fila, 2).Merge();
        ws.Range(fila, 1, fila, 2).Style.Fill.BackgroundColor = principal;
        ws.Row(fila).Height = 24;
        int cab = fila;
        fila++;

        int primera = fila;
        for (int r = 0; r < datos.Count; r++, fila++)
        {
            var d = datos[r];
            ws.Range(fila, 1, fila, 2).Merge();
            var etq = ws.Cell(fila, 1);
            etq.Value = d[0]?.ToString() ?? "";
            etq.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            etq.Style.Alignment.Indent = 1;
            for (int c = 1; c < nCol; c++)
            {
                var cel = ws.Cell(fila, c + 2);
                switch (d[c])
                {
                    case int i: cel.Value = i; break;
                    case double db: cel.Value = db; break;
                    case decimal dc: cel.Value = dc; break;
                    default: cel.Value = d[c]?.ToString() ?? ""; break;
                }
                cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                cel.Style.Alignment.Indent = 1;
                // Formato por posición: 1ª = registros/valor, "% del total" y métrica.
                string cab_c = cabeceras[c];
                cel.Style.NumberFormat.Format = cab_c == "% del total" ? "0.0%"
                    : cab_c == "Registros" ? FmtEntero
                    : FormatoTarjeta(tipoMetrica ?? TipoColumnaExcel.Decimal);
            }
            if (r % 2 == 1) ws.Range(fila, 1, fila, nCol + 1).Style.Fill.BackgroundColor = Banda;
            ws.Row(fila).Height = 19;
            ws.Range(fila, 1, fila, nCol + 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        int ultima = fila - 1;

        // Barras dentro de las celdas (columna de valores principal)
        if (ultima >= primera)
        {
            int colBarra = columnaBarra + 2;   // 1 → C, 2 → D, 3 → E
            var rango = ws.Range(primera, colBarra, ultima, colBarra);
            rango.AddConditionalFormat().DataBar(colorBarra).LowestValue().HighestValue();
        }

        var borde = ws.Range(cab, 1, ultima, nCol + 1);
        borde.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        borde.Style.Border.OutsideBorderColor = XLColor.FromHtml("#cbd5e1");
        borde.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        borde.Style.Border.InsideBorderColor = BordeSuave;
        fila += 2;
    }

    // ===== Utilidades =====

    private static string FormatoTarjeta(TipoColumnaExcel t) => t switch
    {
        TipoColumnaExcel.Moneda => FmtMoneda,
        TipoColumnaExcel.Entero => FmtEntero,
        _ => FmtDecimal
    };

    private static int IndiceEtiqueta(IReadOnlyList<ColumnaExcel> columnas)
    {
        for (int i = 0; i < columnas.Count; i++)
            if (columnas[i].Tipo == TipoColumnaExcel.Texto && ReEtiqueta.IsMatch(columnas[i].Nombre)) return i;
        for (int i = 0; i < columnas.Count; i++)
            if (columnas[i].Tipo == TipoColumnaExcel.Texto) return i;
        return -1;
    }

    private static string Cad(IReadOnlyList<object?> fila, int i) =>
        i < fila.Count && fila[i] is not null ? (fila[i]!.ToString() ?? "").Trim() : "";

    private static decimal? Num(IReadOnlyList<object?> fila, int i)
    {
        if (i >= fila.Count) return null;
        return fila[i] switch
        {
            decimal d => d,
            double db => (decimal)db,
            int n => n,
            long l => l,
            float fl => (decimal)fl,
            _ => null
        };
    }

    private static DateTime? Fecha(IReadOnlyList<object?> fila, int i) =>
        i < fila.Count && fila[i] is DateTime dt ? dt : null;

    internal static XLColor Mezclar(XLColor c, double haciaBlanco)
    {
        int Mix(int v) => (int)Math.Round(v + (255 - v) * haciaBlanco);
        return XLColor.FromArgb(Mix(c.Color.R), Mix(c.Color.G), Mix(c.Color.B));
    }
}
