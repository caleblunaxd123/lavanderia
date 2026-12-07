using ClosedXML.Excel;

namespace Lavanderia.Api.Infrastructure;

public sealed record IndicadorExcel(string Etiqueta, decimal? Valor, TipoColumnaExcel Tipo, string? Texto = null, string? Nota = null);

/// <summary>Tabla de una sección del dashboard. <paramref name="ColumnaBarra"/>: índice de la columna que lleva barras dentro de las celdas (-1 = ninguna).</summary>
public sealed record TablaExcel(IReadOnlyList<ColumnaExcel> Columnas, IReadOnlyList<IReadOnlyList<object?>> Filas, int ColumnaBarra = -1);

public sealed record SeccionExcel(string Titulo, IReadOnlyList<IndicadorExcel> Indicadores, TablaExcel? Tabla);

/// <summary>
/// Excel de un tablero (dashboard): una sola hoja con secciones apiladas; cada sección puede traer
/// tarjetas de indicadores y/o una tabla con barras dentro de las celdas.
/// </summary>
public static class ExcelDashboard
{
    private static readonly XLColor Gris = XLColor.FromHtml("#64748b");
    private static readonly XLColor Banda = XLColor.FromHtml("#f4f7fb");
    private static readonly XLColor BordeSuave = XLColor.FromHtml("#e2e8f0");
    private static readonly XLColor BordeExt = XLColor.FromHtml("#cbd5e1");
    private static readonly XLColor Oscuro = XLColor.FromHtml("#0f172a");
    private static readonly XLColor TotalFondo = XLColor.FromHtml("#e8eef7");

    private const int NCols = 8; // A..H

    public static byte[] Construir(string negocio, string titulo, string subtitulo,
        IReadOnlyList<SeccionExcel> secciones, string? colorMarca = null)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Dashboard");
        var principal = ExcelReporte.ParsearColor(colorMarca) ?? XLColor.FromHtml("#0f3d5e");
        var textoCab = ExcelReporte.Luminancia(principal) > 0.6 ? Oscuro : XLColor.White;
        var barra = ExcelResumen.Mezclar(principal, 0.55);
        ws.TabColor = principal;
        ws.ShowGridLines = false;

        // A = etiquetas (ancha); B..H = valores. Tarjetas: A | B:C | D:E | F:G (≈ mismo ancho).
        ws.Column(1).Width = 34;
        for (int c = 2; c <= NCols; c++) ws.Column(c).Width = 17;
        ws.Column(NCols + 1).Width = 3;

        Linea(ws, 1, negocio, 18, true, principal, false);
        Linea(ws, 2, titulo, 13, true, Oscuro, false);
        Linea(ws, 3, subtitulo, 9.5, false, Gris, true);
        ws.Row(1).Height = 28;
        ws.Range(4, 1, 4, NCols).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        ws.Range(4, 1, 4, NCols).Style.Border.BottomBorderColor = principal;
        ws.Row(4).Height = 6;

        int fila = 6;
        foreach (var sec in secciones)
        {
            if (sec.Indicadores.Count == 0 && (sec.Tabla is null || sec.Tabla.Filas.Count == 0)) continue;

            // ---- Título de sección ----
            var rango = ws.Range(fila, 1, fila, NCols);
            rango.Merge();
            ws.Cell(fila, 1).Value = sec.Titulo;
            ws.Cell(fila, 1).Style.Font.Bold = true;
            ws.Cell(fila, 1).Style.Font.FontSize = 12.5;
            ws.Cell(fila, 1).Style.Font.FontColor = principal;
            ws.Cell(fila, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            rango.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            rango.Style.Border.BottomBorderColor = BordeExt;
            ws.Row(fila).Height = 22;
            fila += 2;

            // ---- Tarjetas (4 por fila) ----
            if (sec.Indicadores.Count > 0)
            {
                for (int i = 0; i < sec.Indicadores.Count; i++)
                {
                    int f0 = fila + (i / 4) * 4;
                    int[] colIni = { 1, 2, 4, 6 };
                    int[] colFin = { 1, 3, 5, 7 };
                    Tarjeta(ws, f0, colIni[i % 4], colFin[i % 4], sec.Indicadores[i], principal);
                }
                fila += ((sec.Indicadores.Count + 3) / 4) * 4;
            }

            // ---- Tabla ----
            if (sec.Tabla is { Filas.Count: > 0 } t)
            {
                Tabla(ws, ref fila, t, principal, textoCab, barra);
            }
            fila++;
        }

        // ---- Impresión ----
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.Left = ws.PageSetup.Margins.Right = 0.4;
        ws.PageSetup.Footer.Left.AddText($"{negocio} · {titulo}");
        var pie = ws.PageSetup.Footer.Right;
        pie.AddText("Página ");
        pie.AddText(XLHFPredefinedText.PageNumber);
        pie.AddText(" de ");
        pie.AddText(XLHFPredefinedText.NumberOfPages);

        wb.Properties.Title = titulo;
        wb.Properties.Author = negocio;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Linea(IXLWorksheet ws, int fila, string texto, double tamano, bool negrita, XLColor color, bool cursiva)
    {
        ws.Range(fila, 1, fila, NCols).Merge();
        var cel = ws.Cell(fila, 1);
        cel.Value = texto;
        cel.Style.Font.FontSize = tamano;
        cel.Style.Font.Bold = negrita;
        cel.Style.Font.Italic = cursiva;
        cel.Style.Font.FontColor = color;
        cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
    }

    private static void Tarjeta(IXLWorksheet ws, int fila, int c1, int c2, IndicadorExcel ind, XLColor principal)
    {
        var lbl = ws.Range(fila, c1, fila, c2);
        if (c2 > c1) lbl.Merge();
        ws.Cell(fila, c1).Value = ind.Etiqueta;
        lbl.Style.Font.FontSize = 9;
        lbl.Style.Font.Bold = true;
        lbl.Style.Font.FontColor = Gris;
        lbl.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        lbl.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        lbl.Style.Alignment.Indent = 1;
        lbl.Style.Alignment.WrapText = true;
        ws.Row(fila).Height = 24;

        var val = ws.Range(fila + 1, c1, fila + 1, c2);
        if (c2 > c1) val.Merge();
        var cel = ws.Cell(fila + 1, c1);
        if (!string.IsNullOrEmpty(ind.Texto)) cel.Value = ind.Texto;
        else if (ind.Valor.HasValue)
        {
            cel.Value = ind.Tipo == TipoColumnaExcel.Porcentaje ? ind.Valor.Value / 100m : ind.Valor.Value;
            val.Style.NumberFormat.Format = ExcelReporte.FormatoDe(ind.Tipo);
        }
        val.Style.Font.FontSize = 20;
        val.Style.Font.Bold = true;
        val.Style.Font.FontColor = Oscuro;
        val.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        val.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        val.Style.Alignment.Indent = 1;
        ws.Row(fila + 1).Height = 32;

        var nota = ws.Range(fila + 2, c1, fila + 2, c2);
        if (c2 > c1) nota.Merge();
        ws.Cell(fila + 2, c1).Value = ind.Nota ?? "";
        nota.Style.Font.FontSize = 8.5;
        nota.Style.Font.FontColor = Gris;
        nota.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        nota.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        nota.Style.Alignment.Indent = 1;
        nota.Style.Alignment.WrapText = true;
        ws.Row(fila + 2).Height = 18;

        var caja = ws.Range(fila, c1, fila + 2, c2);
        caja.Style.Fill.BackgroundColor = Banda;
        caja.Style.Border.TopBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.TopBorderColor = principal;
        caja.Style.Border.LeftBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.LeftBorderColor = XLColor.White;
        caja.Style.Border.RightBorder = XLBorderStyleValues.Thick;
        caja.Style.Border.RightBorderColor = XLColor.White;
    }

    private static void Tabla(IXLWorksheet ws, ref int fila, TablaExcel t, XLColor principal, XLColor textoCab, XLColor barra)
    {
        int nCols = Math.Min(t.Columnas.Count, NCols);
        int cab = fila;
        for (int c = 0; c < nCols; c++)
        {
            var cel = ws.Cell(cab, c + 1);
            cel.Value = t.Columnas[c].Nombre;
            cel.Style.Font.Bold = true;
            cel.Style.Font.FontColor = textoCab;
            cel.Style.Fill.BackgroundColor = principal;
            cel.Style.Alignment.Horizontal = ExcelReporte.EsNumerica(t.Columnas[c].Tipo)
                ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
            cel.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cel.Style.Alignment.Indent = 1;
            cel.Style.Alignment.WrapText = true;
        }
        ws.Row(cab).Height = 24;

        int primera = cab + 1;
        for (int r = 0; r < t.Filas.Count; r++)
        {
            int fr = primera + r;
            for (int c = 0; c < nCols; c++)
                ExcelReporte.EscribirCelda(ws.Cell(fr, c + 1), c < t.Filas[r].Count ? t.Filas[r][c] : null, t.Columnas[c].Tipo);
            if (r % 2 == 1) ws.Range(fr, 1, fr, nCols).Style.Fill.BackgroundColor = Banda;
            ws.Row(fr).Height = 19;
        }
        int ultimaDato = primera + t.Filas.Count - 1;

        for (int c = 0; c < nCols; c++)
        {
            var rg = ws.Range(primera, c + 1, ultimaDato, c + 1);
            rg.Style.NumberFormat.Format = ExcelReporte.FormatoDe(t.Columnas[c].Tipo);
            rg.Style.Alignment.Horizontal = t.Columnas[c].Tipo switch
            {
                TipoColumnaExcel.Texto => XLAlignmentHorizontalValues.Left,
                TipoColumnaExcel.Fecha or TipoColumnaExcel.FechaHora => XLAlignmentHorizontalValues.Center,
                _ => XLAlignmentHorizontalValues.Right
            };
            if (t.Columnas[c].Tipo is not (TipoColumnaExcel.Fecha or TipoColumnaExcel.FechaHora))
                rg.Style.Alignment.Indent = 1;
        }

        int ultima = ultimaDato;
        if (t.Columnas.Take(nCols).Any(c => c.Total))
        {
            int ft = ultimaDato + 1;
            ultima = ft;
            var rf = ws.Range(ft, 1, ft, nCols);
            rf.Style.Font.Bold = true;
            rf.Style.Fill.BackgroundColor = TotalFondo;
            rf.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            rf.Style.Border.TopBorderColor = principal;
            if (!t.Columnas[0].Total) ws.Cell(ft, 1).Value = "TOTAL";
            ws.Cell(ft, 1).Style.Alignment.Indent = 1;
            for (int c = 0; c < nCols; c++)
            {
                if (!t.Columnas[c].Total) continue;
                var letra = ws.Column(c + 1).ColumnLetter();
                var cel = ws.Cell(ft, c + 1);
                cel.FormulaA1 = $"SUM({letra}{primera}:{letra}{ultimaDato})";
                cel.Style.NumberFormat.Format = ExcelReporte.FormatoDe(t.Columnas[c].Tipo);
                cel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                cel.Style.Alignment.Indent = 1;
            }
            ws.Row(ft).Height = 21;
        }

        if (t.ColumnaBarra >= 0 && t.ColumnaBarra < nCols)
            ws.Range(primera, t.ColumnaBarra + 1, ultimaDato, t.ColumnaBarra + 1)
              .AddConditionalFormat().DataBar(barra).LowestValue().HighestValue();

        var borde = ws.Range(cab, 1, ultima, nCols);
        borde.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        borde.Style.Border.OutsideBorderColor = BordeExt;
        borde.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        borde.Style.Border.InsideBorderColor = BordeSuave;
        borde.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        fila = ultima + 2;
    }
}
