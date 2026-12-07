using System.Drawing;
using ClosedXML.Excel;

namespace Lavanderia.Api.Infrastructure;

public sealed record StatPanel(string Etiqueta, decimal? Valor, TipoColumnaExcel Tipo, string? Delta, int Signo);
public sealed record OrdenPanel(string Numero, string Cliente, string Servicio, string Estado, decimal? Total);
public sealed record ParPanel(string Etiqueta, decimal? Valor, TipoColumnaExcel Tipo, string? Texto);
public sealed record AlertaPanel(string Titulo, string Detalle, string Nivel);
public sealed record ServicioPanel(string Nombre, decimal Cantidad, decimal? Total);
public sealed record AreaPanel(string Nombre, int Cantidad);
public sealed record SlaPanel(string Area, int Meta, int Real, int Procesados);
public sealed record EstadoPanel(string Estado, int Cantidad);

public sealed record PanelDatos(
    string Titulo, string Saludo, string Subtitulo, string Fecha, string Actualizado, bool VerFinanzas,
    int EntregadosHoy, int EntregadosSemana, int EntregadosMes, int EntregadosTienda, int EntregadosDomicilio,
    IReadOnlyList<StatPanel> Stats, IReadOnlyList<OrdenPanel> Ordenes,
    int VentasDias, IReadOnlyList<(string etiqueta, decimal valor)> Ventas,
    IReadOnlyList<ServicioPanel> Servicios, IReadOnlyList<ParPanel> ResumenDia,
    IReadOnlyList<AlertaPanel> Atencion, IReadOnlyList<AreaPanel> Areas,
    int? MetaPedidos, int? MetaObjetivo, IReadOnlyList<SlaPanel> Sla, IReadOnlyList<EstadoPanel> Estados);

public sealed record SlaGerencial(string Area, int Meta, int Real, int Procesados, string? Estado);
public sealed record EstancadoGerencial(string Pedido, string Cliente, string Area, int Minutos);

public sealed record GerencialDatos(
    string Fecha, IReadOnlyList<StatPanel> Stats,
    IReadOnlyList<(string etiqueta, decimal valor)> Ventas14,
    IReadOnlyList<(string nombre, decimal valor)> Metodos,
    IReadOnlyList<(string estado, int cantidad)> Embudo,
    IReadOnlyList<ServicioPanel> TopServicios, IReadOnlyList<ParPanel> Hoy, IReadOnlyList<AlertaPanel> Alertas,
    IReadOnlyList<SlaGerencial> Sla, IReadOnlyList<EstancadoGerencial> Estancados);

/// <summary>
/// Excel del panel principal con la MISMA distribución que ve el usuario en la web: banner de saludo,
/// 4 tarjetas, órdenes recientes + curva de ventas, servicios (dona) + resumen del día,
/// atención + flujo por áreas, meta del mes + tiempos por área. En una sola hoja, lista para imprimir.
/// </summary>
public static class ExcelPanel
{
    // Rejilla: A margen | B..I mitad izquierda | J separación | K..R mitad derecha | S margen
    private const int L1 = 2, L2 = 9, R1 = 11, R2 = 18;
    private const double AnchoCol = 10;       // ≈ 75 px
    private const int PxCol = 75;
    private const double FilaPt = 19;        // altura de fila de tabla en puntos (≈ 25 px)

    private static readonly XLColor Oscuro = XLColor.FromHtml("#0f172a");
    private static readonly XLColor Gris = XLColor.FromHtml("#64748b");
    private static readonly XLColor GrisClaro = XLColor.FromHtml("#f1f5f9");
    private static readonly XLColor Banda = XLColor.FromHtml("#f8fafc");
    private static readonly XLColor Borde = XLColor.FromHtml("#d5deea");
    private static readonly XLColor BordeSuave = XLColor.FromHtml("#e8edf4");

    private static readonly string[] AcentosStat = { "#06b6d4", "#22c55e", "#8b5cf6", "#f59e0b" };
    private static readonly string[] PaletaDona = { "#0f4c81", "#06b6d4", "#f59e0b", "#22c55e", "#8b5cf6", "#f43f5e", "#94a3b8" };

    public static byte[] Construir(string negocio, PanelDatos d, string? colorMarca)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Panel principal");
        var b = new Builder(ws, ExcelReporte.ParsearColor(colorMarca) ?? XLColor.FromHtml("#053465"));
        b.Generar(negocio, d);
        wb.Properties.Title = d.Titulo;
        wb.Properties.Author = negocio;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        b.LiberarImagenes();
        return ms.ToArray();
    }

    public static byte[] ConstruirGerencial(string negocio, GerencialDatos g, string? colorMarca)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Vista gerencial");
        var b = new Builder(ws, ExcelReporte.ParsearColor(colorMarca) ?? XLColor.FromHtml("#053465"));
        b.GenerarGerencial(negocio, g);
        wb.Properties.Title = "Vista gerencial";
        wb.Properties.Author = negocio;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        b.LiberarImagenes();
        return ms.ToArray();
    }

    private sealed class Builder
    {
        private readonly IXLWorksheet _ws;
        private readonly XLColor _p;          // color de marca
        private readonly List<MemoryStream> _streams = new();

        public Builder(IXLWorksheet ws, XLColor principal) { _ws = ws; _p = principal; }
        public void LiberarImagenes() { foreach (var s in _streams) s.Dispose(); }

        public void Generar(string negocio, PanelDatos d)
        {
            _ws.Style.Font.FontName = "Segoe UI";
            _ws.Style.Font.FontSize = 10;
            _ws.ShowGridLines = false;
            _ws.TabColor = _p;
            _ws.Column(1).Width = 2;
            for (int c = L1; c <= L2; c++) _ws.Column(c).Width = AnchoCol;
            _ws.Column(10).Width = 2.5;
            for (int c = R1; c <= R2; c++) _ws.Column(c).Width = AnchoCol;
            _ws.Column(19).Width = 2;

            Banner(negocio, d);
            int fila = Tarjetas(d.Stats, 6);
            fila = SeccionOrdenesVentas(d, fila);
            fila = SeccionServiciosResumen(d, fila);
            fila = SeccionAtencionAreas(d, fila);
            fila = SeccionMetaSla(d, fila);

            _ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            _ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
            _ws.PageSetup.FitToPages(1, 0);
            _ws.PageSetup.Margins.Left = _ws.PageSetup.Margins.Right = 0.35;
            _ws.PageSetup.Margins.Top = 0.4;
            _ws.PageSetup.Margins.Bottom = 0.5;
            _ws.PageSetup.Footer.Left.AddText($"{negocio} · {d.Titulo}");
            var pie = _ws.PageSetup.Footer.Right;
            pie.AddText("Página ");
            pie.AddText(XLHFPredefinedText.PageNumber);
            pie.AddText(" de ");
            pie.AddText(XLHFPredefinedText.NumberOfPages);
            _ws.SheetView.ZoomScale = 90;
        }

        // ================= Banner =================
        public void BannerBase(string t1, string t2, string t3)
        {
            var banda = _ws.Range(1, L1, 5, R2);
            banda.Style.Fill.BackgroundColor = _p;
            _ws.Row(1).Height = 8;

            Texto(2, L1, 8, t1, 21, true, XLColor.White, 36);
            Texto(3, L1, 8, t2, 10.5, false, Mezclar(XLColor.White, _p, 0.12), 20);
            Texto(4, L1, 8, t3, 9.5, false, Mezclar(XLColor.White, _p, 0.35), 20);
            _ws.Row(5).Height = 10;
        }

        private void Banner(string negocio, PanelDatos d)
        {
            BannerBase(d.Saludo, $"Tu operación en {negocio}, clara y al día.", $"{d.Fecha}   ·   Actualizado {d.Actualizado}");

            // Tarjeta "Pedidos entregados hoy" dentro del banner
            var caja = _ws.Range(2, 13, 4, R2);
            caja.Style.Fill.BackgroundColor = Mezclar(XLColor.White, _p, 0.88);
            var tit = _ws.Range(2, 13, 2, R2); tit.Merge();
            _ws.Cell(2, 13).Value = "PEDIDOS ENTREGADOS HOY";
            tit.Style.Font.FontSize = 8.5; tit.Style.Font.Bold = true; tit.Style.Font.FontColor = XLColor.FromHtml("#bfe9f2");
            tit.Style.Alignment.Indent = 1; tit.Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
            var num = _ws.Range(3, 13, 3, 14); num.Merge();
            _ws.Cell(3, 13).Value = d.EntregadosHoy;
            num.Style.Font.FontSize = 24; num.Style.Font.Bold = true; num.Style.Font.FontColor = XLColor.White;
            num.Style.Alignment.Indent = 1; num.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            num.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            var det = _ws.Range(3, 15, 3, R2); det.Merge();
            _ws.Cell(3, 15).Value = $"{d.EntregadosSemana} esta semana · {d.EntregadosMes} este mes";
            det.Style.Font.FontSize = 9; det.Style.Font.FontColor = XLColor.FromHtml("#d7eef5");
            det.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center; det.Style.Alignment.WrapText = true;
            var can = _ws.Range(4, 13, 4, R2); can.Merge();
            _ws.Cell(4, 13).Value = $"{d.EntregadosTienda} en tienda   ·   {d.EntregadosDomicilio} a domicilio";
            can.Style.Font.FontSize = 9; can.Style.Font.FontColor = XLColor.FromHtml("#d7eef5");
            can.Style.Alignment.Indent = 1; can.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        }

        // ================= Tarjetas =================
        public int Tarjetas(IReadOnlyList<StatPanel> stats, int fila)
        {
            int[][] cols = { new[] { 2, 5 }, new[] { 6, 9 }, new[] { 11, 14 }, new[] { 15, 18 } };
            for (int i = 0; i < Math.Min(4, stats.Count); i++)
            {
                var s = stats[i];
                var acento = XLColor.FromHtml(AcentosStat[i % AcentosStat.Length]);
                int c1 = cols[i][0], c2 = cols[i][1];

                var lbl = _ws.Range(fila, c1, fila, c2); lbl.Merge();
                _ws.Cell(fila, c1).Value = s.Etiqueta.ToUpperInvariant();
                lbl.Style.Font.FontSize = 8.5; lbl.Style.Font.Bold = true; lbl.Style.Font.FontColor = Gris;
                lbl.Style.Alignment.Indent = 1; lbl.Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
                _ws.Row(fila).Height = 24;

                var val = _ws.Range(fila + 1, c1, fila + 1, c2); val.Merge();
                var cel = _ws.Cell(fila + 1, c1);
                if (s.Valor.HasValue)
                {
                    cel.Value = s.Valor.Value;
                    val.Style.NumberFormat.Format = ExcelReporte.FormatoDe(s.Tipo);
                }
                val.Style.Font.FontSize = 24; val.Style.Font.Bold = true; val.Style.Font.FontColor = Oscuro;
                val.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                val.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                val.Style.Alignment.Indent = 1;
                _ws.Row(fila + 1).Height = 38;

                var del = _ws.Range(fila + 2, c1, fila + 2, c2); del.Merge();
                _ws.Cell(fila + 2, c1).Value = s.Delta ?? "";
                del.Style.Font.FontSize = 9; del.Style.Font.Bold = true;
                del.Style.Font.FontColor = s.Signo > 0 ? XLColor.FromHtml("#15803d") : s.Signo < 0 ? XLColor.FromHtml("#b91c1c") : Gris;
                del.Style.Alignment.Indent = 1; del.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                _ws.Row(fila + 2).Height = 22;

                var caja = _ws.Range(fila, c1, fila + 2, c2);
                caja.Style.Fill.BackgroundColor = XLColor.White;
                caja.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                caja.Style.Border.OutsideBorderColor = Borde;
                var arriba = _ws.Range(fila, c1, fila, c2);
                arriba.Style.Border.TopBorder = XLBorderStyleValues.Thick;
                arriba.Style.Border.TopBorderColor = acento;
            }
            _ws.Row(fila + 3).Height = 12;
            return fila + 4;
        }

        // ================= Órdenes recientes + Ventas =================
        private int SeccionOrdenesVentas(PanelDatos d, int fila)
        {
            int tituloFila = fila;
            Titulo(tituloFila, L1, L2, "Órdenes recientes", _p);
            bool verVentas = d.VerFinanzas;
            Titulo(tituloFila, R1, R2, verVentas ? $"Ventas · últimos {d.VentasDias} días" : "Pedidos por estado", _p);

            // --- Tabla izquierda ---
            int h = tituloFila + 1;
            var cab = new (int c1, int c2, string t, bool der)[]
            {
                (2, 2, "ORDEN", false), (3, 4, "CLIENTE", false), (5, 7, "SERVICIO", false), (8, 8, "ESTADO", false), (9, 9, d.VerFinanzas ? "TOTAL" : "", true)
            };
            CabeceraTabla(h, cab);
            int filas = Math.Min(10, Math.Max(d.Ordenes.Count, 1));
            for (int i = 0; i < filas; i++)
            {
                int r = h + 1 + i;
                _ws.Row(r).Height = FilaPt;
                if (i >= d.Ordenes.Count)
                {
                    if (d.Ordenes.Count == 0 && i == 0) { Combinar(r, 2, 9, "Sin órdenes recientes", Gris, italic: true); }
                    continue;
                }
                var o = d.Ordenes[i];
                Celda(r, 2, 2, o.Numero, bold: true);
                Celda(r, 3, 4, o.Cliente);
                Celda(r, 5, 7, o.Servicio);
                var est = _ws.Cell(r, 8);
                est.Value = o.Estado;
                var (fondo, texto) = ColorEstado(o.Estado);
                est.Style.Fill.BackgroundColor = fondo; est.Style.Font.FontColor = texto; est.Style.Font.Bold = true;
                est.Style.Font.FontSize = 8.5;
                est.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                if (d.VerFinanzas && o.Total.HasValue)
                {
                    var t = _ws.Cell(r, 9);
                    t.Value = o.Total.Value;
                    t.Style.NumberFormat.Format = ExcelReporte.FormatoDe(TipoColumnaExcel.Moneda);
                    t.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    t.Style.Font.Bold = true;
                }
                if (i % 2 == 1) { _ws.Range(r, 2, r, 7).Style.Fill.BackgroundColor = Banda; _ws.Cell(r, 9).Style.Fill.BackgroundColor = Banda; }
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorderColor = Borde;
                _ws.Range(r, 2, r, 9).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            int finIzq = h + 10;
            Caja(tituloFila, L1, finIzq, L2);

            // --- Derecha: curva de ventas (imagen) o estados ---
            int finDer;
            if (verVentas)
            {
                for (int r = h; r <= finIzq; r++) _ws.Row(r).Height = FilaPt;
                if (OperatingSystem.IsWindows())
                {
                    var serie = d.Ventas;
                    var png = GraficosPanel.Linea(serie, Color.FromArgb(_p.Color.R, _p.Color.G, _p.Color.B), PxCol * 8 * 2, (AltoPx(h, finIzq) - 6) * 2);
                    Imagen(png, h, R1, PxCol * 8, AltoPx(h, finIzq) - 6, 2, 2);
                }
                finDer = finIzq;
            }
            else
            {
                CabeceraTabla(h, new (int, int, string, bool)[] { (11, 15, "ESTADO", false), (16, 18, "PEDIDOS", true) });
                int max = Math.Max(1, d.Estados.Count == 0 ? 1 : d.Estados.Max(e => e.Cantidad));
                for (int i = 0; i < Math.Min(9, d.Estados.Count); i++)
                {
                    int r = h + 1 + i;
                    Celda(r, 11, 15, d.Estados[i].Estado);
                    var c = _ws.Cell(r, 16); _ws.Range(r, 16, r, 18).Merge();
                    c.Value = d.Estados[i].Cantidad; c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; c.Style.Font.Bold = true;
                }
                if (d.Estados.Count > 0)
                    _ws.Range(h + 1, 16, h + Math.Min(9, d.Estados.Count), 18).AddConditionalFormat().DataBar(Mezclar(_p, XLColor.White, 0.55)).LowestValue().HighestValue();
                finDer = finIzq;
            }
            Caja(tituloFila, R1, finDer, R2);
            return Math.Max(finIzq, finDer) + 2;
        }

        // ================= Servicios (dona) + Resumen del día =================
        private int SeccionServiciosResumen(PanelDatos d, int fila)
        {
            Titulo(fila, L1, L2, "Servicios más solicitados", _p);
            Titulo(fila, R1, R2, "Resumen del día", _p);
            int h = fila + 1;
            int alto = 8; // filas de contenido (8 × 19 pt ≈ 202 px: cabe la dona)

            // --- Izquierda: dona + leyenda ---
            for (int r = h; r < h + alto; r++) _ws.Row(r).Height = FilaPt;
            var items = d.Servicios.Take(7).ToList();
            var colores = PaletaDona.Select(XLColor.FromHtml).ToList();
            if (items.Count == 0)
            {
                Combinar(h + 1, 2, 9, "Aún no hay servicios registrados", Gris, italic: true);
            }
            else
            {
                bool fin = d.VerFinanzas;
                var datos = items.Select(s => (s.Nombre, fin && s.Total.HasValue ? s.Total.Value : s.Cantidad)).ToList();
                decimal suma = datos.Sum(x => x.Item2);
                if (OperatingSystem.IsWindows())
                {
                    var png = GraficosPanel.Dona(datos, colores.Select(c => Color.FromArgb(c.Color.R, c.Color.G, c.Color.B)).ToList(), 400,
                        fin ? "S/ " + suma.ToString("#,##0", new System.Globalization.CultureInfo("es-PE")) : suma.ToString("#,##0", new System.Globalization.CultureInfo("es-PE")),
                        fin ? "facturado" : "unidades");
                    Imagen(png, h, 2, 196, 196, 8, 3);
                }
                // Leyenda en E:I
                CabeceraTabla(h, new (int, int, string, bool)[] { (5, 7, "SERVICIO", false), (8, 8, "%", true), (9, 9, fin ? "S/" : "CANT.", true) });
                for (int i = 0; i < items.Count; i++)
                {
                    int r = h + 1 + i;
                    var rango = _ws.Range(r, 5, r, 7); rango.Merge();
                    var rt = _ws.Cell(r, 5).GetRichText();
                    rt.AddText("● ").SetFontColor(colores[i % colores.Count]).SetFontSize(11);
                    rt.AddText(items[i].Nombre).SetFontColor(Oscuro);
                    rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    var pct = suma > 0 ? datos[i].Item2 / suma : 0;
                    var cp = _ws.Cell(r, 8); cp.Value = (double)pct; cp.Style.NumberFormat.Format = "0%";
                    cp.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; cp.Style.Font.Bold = true;
                    var cv = _ws.Cell(r, 9);
                    cv.Value = fin ? (items[i].Total ?? 0) : items[i].Cantidad;
                    cv.Style.NumberFormat.Format = fin ? "#,##0" : "General";
                    cv.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    _ws.Range(r, 5, r, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    _ws.Range(r, 5, r, 9).Style.Border.BottomBorderColor = Borde;
                    _ws.Range(r, 5, r, 9).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
            }
            int finIzq = h + alto - 1;
            Caja(fila, L1, finIzq, L2);

            // --- Derecha: resumen del día (etiqueta | valor) ---
            int n = Math.Min(alto, d.ResumenDia.Count);
            for (int i = 0; i < n; i++)
            {
                int r = h + i;
                var p = d.ResumenDia[i];
                var l = _ws.Range(r, 11, r, 15); l.Merge();
                _ws.Cell(r, 11).Value = p.Etiqueta;
                l.Style.Font.FontColor = Gris; l.Style.Alignment.Indent = 1;
                var v = _ws.Range(r, 16, r, 18); v.Merge();
                var cv = _ws.Cell(r, 16);
                if (!string.IsNullOrEmpty(p.Texto)) cv.Value = p.Texto;
                else if (p.Valor.HasValue) { cv.Value = p.Valor.Value; v.Style.NumberFormat.Format = ExcelReporte.FormatoDe(p.Tipo); }
                v.Style.Font.Bold = true; v.Style.Font.FontSize = 11; v.Style.Font.FontColor = Oscuro;
                v.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; v.Style.Alignment.Indent = 1;
                if (i % 2 == 0) _ws.Range(r, 11, r, 18).Style.Fill.BackgroundColor = Banda;
                _ws.Range(r, 11, r, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r, 11, r, 18).Style.Border.BottomBorderColor = Borde;
                _ws.Range(r, 11, r, 18).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            Caja(fila, R1, finIzq, R2);
            return finIzq + 2;
        }

        // ================= Atención + Flujo por áreas =================
        private int SeccionAtencionAreas(PanelDatos d, int fila)
        {
            Titulo(fila, L1, L2, "Atención hoy", XLColor.FromHtml("#dc2626"));
            Titulo(fila, R1, R2, "Flujo por áreas", _p);
            int h = fila + 1;

            // Izquierda: alertas (2 filas cada una)
            int r = h;
            if (d.Atencion.Count == 0)
            {
                Combinar(r, 2, 9, "✓ Todo en orden: no hay avisos pendientes", XLColor.FromHtml("#15803d"), bold: true);
                _ws.Row(r).Height = 26;
                r++;
            }
            foreach (var a in d.Atencion.Take(8))
            {
                var color = a.Nivel switch { "critica" => "#dc2626", "advertencia" => "#d97706", _ => "#2563eb" };
                var t = _ws.Range(r, 2, r, 9); t.Merge();
                var rt = _ws.Cell(r, 2).GetRichText();
                rt.AddText("▌ ").SetFontColor(XLColor.FromHtml(color)).SetFontSize(12);
                rt.AddText(a.Titulo).SetBold().SetFontColor(Oscuro);
                t.Style.Alignment.Indent = 1; t.Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
                _ws.Row(r).Height = 21;
                var dt = _ws.Range(r + 1, 2, r + 1, 9); dt.Merge();
                _ws.Cell(r + 1, 2).Value = a.Detalle;
                dt.Style.Font.FontSize = 9; dt.Style.Font.FontColor = Gris;
                dt.Style.Alignment.Indent = 3; dt.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top; dt.Style.Alignment.WrapText = true;
                _ws.Row(r + 1).Height = 26;
                _ws.Range(r + 1, 2, r + 1, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r + 1, 2, r + 1, 9).Style.Border.BottomBorderColor = Borde;
                r += 2;
            }
            int finIzq = Math.Max(r - 1, h + 5);
            Caja(fila, L1, finIzq, L2);

            // Derecha: áreas con barras
            CabeceraTabla(h, new (int, int, string, bool)[] { (11, 14, "ÁREA", false), (15, 18, "PEDIDOS EN EL ÁREA", true) });
            var areas = d.Areas.Take(12).ToList();
            for (int i = 0; i < areas.Count; i++)
            {
                int rr = h + 1 + i;
                _ws.Row(rr).Height = FilaPt;
                Celda(rr, 11, 14, areas[i].Nombre);
                _ws.Range(rr, 15, rr, 18).Merge();
                var c = _ws.Cell(rr, 15); c.Value = areas[i].Cantidad; c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                c.Style.Font.Bold = true; c.Style.Alignment.Indent = 1; c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Range(rr, 11, rr, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(rr, 11, rr, 18).Style.Border.BottomBorderColor = Borde;
            }
            if (areas.Count == 0) Combinar(h + 1, 11, 18, "Sin pedidos en las áreas", Gris, italic: true);
            else _ws.Range(h + 1, 15, h + areas.Count, 18).AddConditionalFormat().DataBar(Mezclar(_p, XLColor.White, 0.5)).LowestValue().HighestValue();
            int finDer = Math.Max(h + Math.Max(areas.Count, 5), finIzq);
            Caja(fila, R1, finDer, R2);
            return Math.Max(finIzq, finDer) + 2;
        }

        // ================= Meta + Tiempos por área =================
        private int SeccionMetaSla(PanelDatos d, int fila)
        {
            Titulo(fila, L1, L2, "Meta de pedidos del mes", _p);
            Titulo(fila, R1, R2, "Tiempo promedio por área", _p);
            int h = fila + 1;

            // Izquierda: meta + estados
            int r = h;
            if (d.MetaObjetivo is > 0)
            {
                int pedidos = d.MetaPedidos ?? 0, meta = d.MetaObjetivo.Value;
                int pct = (int)Math.Min(100, Math.Round(pedidos * 100.0 / meta));
                var big = _ws.Range(r, 2, r, 5); big.Merge();
                _ws.Cell(r, 2).Value = $"{pedidos} / {meta}";
                big.Style.Font.FontSize = 22; big.Style.Font.Bold = true; big.Style.Font.FontColor = Oscuro;
                big.Style.Alignment.Indent = 1; big.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Row(r).Height = 38;
                var pc = _ws.Range(r, 6, r, 9); pc.Merge();
                _ws.Cell(r, 6).Value = $"{pct}% de la meta";
                pc.Style.Font.Bold = true; pc.Style.Font.FontColor = XLColor.FromHtml(pct >= 100 ? "#15803d" : "#0f766e");
                pc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; pc.Style.Alignment.Indent = 1;
                pc.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                r++;
                var barra = _ws.Range(r, 2, r, 9); barra.Merge();
                _ws.Cell(r, 2).Value = pct;
                barra.Style.NumberFormat.Format = ";;;";   // se ve solo la barra
                barra.AddConditionalFormat().DataBar(XLColor.FromHtml("#14b8a6")).Minimum(XLCFContentType.Number, 0).Maximum(XLCFContentType.Number, 100);
                _ws.Range(r, 2, r, 9).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                _ws.Range(r, 2, r, 9).Style.Border.OutsideBorderColor = Borde;
                _ws.Row(r).Height = 22;
                r += 2;
            }
            else
            {
                Combinar(r, 2, 9, "Sin meta mensual configurada", Gris, italic: true);
                r += 2;
            }

            if (d.Estados.Count > 0)
            {
                CabeceraTabla(r, new (int, int, string, bool)[] { (2, 6, "ESTADO DE LOS PEDIDOS", false), (7, 9, "PEDIDOS", true) });
                r++;
                int ini = r;
                foreach (var e in d.Estados.Take(8))
                {
                    _ws.Row(r).Height = FilaPt;
                    Celda(r, 2, 6, e.Estado);
                    _ws.Range(r, 7, r, 9).Merge();
                    var c = _ws.Cell(r, 7); c.Value = e.Cantidad; c.Style.Font.Bold = true;
                    c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; c.Style.Alignment.Indent = 1; c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    _ws.Range(r, 2, r, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    _ws.Range(r, 2, r, 9).Style.Border.BottomBorderColor = Borde;
                    r++;
                }
                _ws.Range(ini, 7, r - 1, 9).AddConditionalFormat().DataBar(Mezclar(_p, XLColor.White, 0.5)).LowestValue().HighestValue();
            }
            int finIzq = r - 1;
            Caja(fila, L1, finIzq, L2);

            // Derecha: tiempos por área
            CabeceraTabla(h, new (int, int, string, bool)[] { (11, 14, "ÁREA", false), (15, 15, "META", true), (16, 16, "REAL", true), (17, 18, "PROCESADOS", true) });
            int rr = h + 1;
            foreach (var s in d.Sla.Take(12))
            {
                _ws.Row(rr).Height = FilaPt;
                Celda(rr, 11, 14, s.Area);
                var cm = _ws.Cell(rr, 15); cm.Value = s.Meta; cm.Style.NumberFormat.Format = "0\" min\"";
                var cr = _ws.Cell(rr, 16); cr.Value = s.Real; cr.Style.NumberFormat.Format = "0\" min\"";
                cr.Style.Font.Bold = true;
                cr.Style.Font.FontColor = s.Meta > 0 && s.Real > s.Meta * 1.2 ? XLColor.FromHtml("#b91c1c") : XLColor.FromHtml("#15803d");
                _ws.Range(rr, 17, rr, 18).Merge();
                var cp = _ws.Cell(rr, 17); cp.Value = s.Procesados;
                foreach (var cc in new[] { cm, cr, cp }) { cc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; cc.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center; }
                _ws.Range(rr, 11, rr, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(rr, 11, rr, 18).Style.Border.BottomBorderColor = Borde;
                rr++;
            }
            if (d.Sla.Count == 0) Combinar(h + 1, 11, 18, "Sin datos de tiempos por área", Gris, italic: true);
            int finDer = Math.Max(rr - 1, h + 3);
            Caja(fila, R1, finDer, R2);
            return Math.Max(finIzq, finDer) + 2;
        }

        // ================= VISTA GERENCIAL =================
        public void GenerarGerencial(string negocio, GerencialDatos g)
        {
            _ws.Style.Font.FontName = "Segoe UI";
            _ws.Style.Font.FontSize = 10;
            _ws.ShowGridLines = false;
            _ws.TabColor = _p;
            _ws.Column(1).Width = 2;
            for (int c = L1; c <= L2; c++) _ws.Column(c).Width = AnchoCol;
            _ws.Column(10).Width = 2.5;
            for (int c = R1; c <= R2; c++) _ws.Column(c).Width = AnchoCol;
            _ws.Column(19).Width = 2;

            BannerBase("Vista gerencial", "El pulso del negocio: ventas, rentabilidad, cobranza, operación e inventario.", $"{negocio}   ·   {g.Fecha}");
            int fila = Tarjetas(g.Stats, 6);

            // --- Ventas 14 días (barras) | ¿Cómo nos pagan? (dona) ---
            Titulo(fila, L1, L2, $"Ventas de los últimos {g.Ventas14.Count} días", _p);
            Titulo(fila, R1, R2, "¿Cómo nos pagan? (mes)", _p);
            int h = fila + 1;
            const int alto = 10;
            for (int r = h; r < h + alto; r++) _ws.Row(r).Height = FilaPt;
            if (OperatingSystem.IsWindows())
            {
                var png = GraficosPanel.Barras(g.Ventas14, Color.FromArgb(_p.Color.R, _p.Color.G, _p.Color.B), PxCol * 8 * 2, (AltoPx(h, h + alto - 1) - 6) * 2);
                Imagen(png, h, L1, PxCol * 8, AltoPx(h, h + alto - 1) - 6, 2, 2);
            }
            var pal = PaletaDona.Select(XLColor.FromHtml).ToList();
            var metodos = g.Metodos.ToList();
            decimal totalMetodos = metodos.Sum(m => m.valor);
            if (totalMetodos <= 0) Combinar(h + 1, R1, R2, "Sin cobros registrados este mes", Gris, italic: true);
            else
            {
                if (OperatingSystem.IsWindows())
                {
                    var png = GraficosPanel.Dona(metodos.Select(m => (m.nombre, m.valor)).ToList(), pal.Select(c => Color.FromArgb(c.Color.R, c.Color.G, c.Color.B)).ToList(), 400,
                        "S/ " + totalMetodos.ToString("#,##0", new System.Globalization.CultureInfo("es-PE")), "cobrado");
                    Imagen(png, h, R1, 200, 200, 8, 3);
                }
                CabeceraTabla(h, new (int, int, string, bool)[] { (14, 16, "MÉTODO", false), (17, 17, "%", true), (18, 18, "S/", true) });
                for (int i = 0; i < metodos.Count; i++)
                {
                    int r = h + 1 + i;
                    var rango = _ws.Range(r, 14, r, 16); rango.Merge();
                    var rt = _ws.Cell(r, 14).GetRichText();
                    rt.AddText("● ").SetFontColor(pal[i % pal.Count]).SetFontSize(11);
                    rt.AddText(metodos[i].nombre).SetFontColor(Oscuro);
                    rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    var cp = _ws.Cell(r, 17); cp.Value = (double)(metodos[i].valor / totalMetodos); cp.Style.NumberFormat.Format = "0%";
                    cp.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; cp.Style.Font.Bold = true;
                    var cv = _ws.Cell(r, 18); cv.Value = metodos[i].valor; cv.Style.NumberFormat.Format = "#,##0";
                    cv.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    _ws.Range(r, 14, r, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    _ws.Range(r, 14, r, 18).Style.Border.BottomBorderColor = Borde;
                    _ws.Range(r, 14, r, 18).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
            }
            Caja(fila, L1, h + alto - 1, L2);
            Caja(fila, R1, h + alto - 1, R2);
            fila = h + alto + 1;

            // --- Pedidos en operación | Servicios que más facturan ---
            Titulo(fila, L1, L2, "Pedidos en operación", _p);
            Titulo(fila, R1, R2, "Servicios que más facturan (mes)", _p);
            h = fila + 1;
            CabeceraTabla(h, new (int, int, string, bool)[] { (2, 5, "ESTADO", false), (6, 9, "PEDIDOS", true) });
            for (int i = 0; i < g.Embudo.Count; i++)
            {
                int r = h + 1 + i;
                _ws.Row(r).Height = FilaPt;
                Celda(r, 2, 5, g.Embudo[i].estado);
                _ws.Range(r, 6, r, 9).Merge();
                var c = _ws.Cell(r, 6); c.Value = g.Embudo[i].cantidad; c.Style.Font.Bold = true;
                c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; c.Style.Alignment.Indent = 1;
                c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorderColor = Borde;
            }
            if (g.Embudo.Count > 0)
                _ws.Range(h + 1, 6, h + g.Embudo.Count, 9).AddConditionalFormat().DataBar(Mezclar(_p, XLColor.White, 0.5)).LowestValue().HighestValue();
            int finIzq = h + Math.Max(g.Embudo.Count, 5);

            CabeceraTabla(h, new (int, int, string, bool)[] { (11, 14, "SERVICIO", false), (15, 16, "CANT.", true), (17, 18, "FACTURADO", true) });
            for (int i = 0; i < g.TopServicios.Count; i++)
            {
                int r = h + 1 + i;
                _ws.Row(r).Height = FilaPt;
                Celda(r, 11, 14, g.TopServicios[i].Nombre);
                _ws.Range(r, 15, r, 16).Merge();
                var cc = _ws.Cell(r, 15); cc.Value = g.TopServicios[i].Cantidad; cc.Style.NumberFormat.Format = "General";
                cc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; cc.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Range(r, 17, r, 18).Merge();
                var ct = _ws.Cell(r, 17); ct.Value = g.TopServicios[i].Total ?? 0; ct.Style.NumberFormat.Format = ExcelReporte.FormatoDe(TipoColumnaExcel.Moneda);
                ct.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; ct.Style.Font.Bold = true; ct.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Range(r, 11, r, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r, 11, r, 18).Style.Border.BottomBorderColor = Borde;
            }
            if (g.TopServicios.Count == 0) Combinar(h + 1, 11, 18, "Aún no hay servicios facturados este mes", Gris, italic: true);
            else _ws.Range(h + 1, 17, h + g.TopServicios.Count, 18).AddConditionalFormat().DataBar(Mezclar(_p, XLColor.White, 0.5)).LowestValue().HighestValue();
            int finDer = h + Math.Max(g.TopServicios.Count, 5);
            finIzq = Math.Max(finIzq, finDer);
            Caja(fila, L1, finIzq, L2);
            Caja(fila, R1, finIzq, R2);
            fila = finIzq + 2;

            // --- Hoy | Alertas ---
            Titulo(fila, L1, L2, "Hoy", _p);
            Titulo(fila, R1, R2, "Alertas", XLColor.FromHtml("#dc2626"));
            h = fila + 1;
            for (int i = 0; i < g.Hoy.Count; i++)
            {
                int r = h + i;
                _ws.Row(r).Height = FilaPt;
                var l = _ws.Range(r, 2, r, 6); l.Merge();
                _ws.Cell(r, 2).Value = g.Hoy[i].Etiqueta;
                l.Style.Font.FontColor = Gris; l.Style.Alignment.Indent = 1;
                var v = _ws.Range(r, 7, r, 9); v.Merge();
                var cv = _ws.Cell(r, 7);
                if (!string.IsNullOrEmpty(g.Hoy[i].Texto)) cv.Value = g.Hoy[i].Texto;
                else if (g.Hoy[i].Valor.HasValue) { cv.Value = g.Hoy[i].Valor!.Value; v.Style.NumberFormat.Format = ExcelReporte.FormatoDe(g.Hoy[i].Tipo); }
                v.Style.Font.Bold = true; v.Style.Font.FontSize = 11; v.Style.Font.FontColor = Oscuro;
                v.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; v.Style.Alignment.Indent = 1;
                if (i % 2 == 0) _ws.Range(r, 2, r, 9).Style.Fill.BackgroundColor = Banda;
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(r, 2, r, 9).Style.Border.BottomBorderColor = Borde;
                _ws.Range(r, 2, r, 9).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            finIzq = h + Math.Max(g.Hoy.Count, 4);

            int ra = h;
            if (g.Alertas.Count == 0)
            {
                Combinar(ra, 11, 18, "✓ Todo en orden: sin alertas", XLColor.FromHtml("#15803d"), bold: true);
                _ws.Row(ra).Height = 26; ra++;
            }
            foreach (var a in g.Alertas.Take(6))
            {
                var color = a.Nivel switch { "critica" => "#dc2626", "advertencia" => "#d97706", _ => "#2563eb" };
                var t = _ws.Range(ra, 11, ra, 18); t.Merge();
                var rt = _ws.Cell(ra, 11).GetRichText();
                rt.AddText("▌ ").SetFontColor(XLColor.FromHtml(color)).SetFontSize(12);
                rt.AddText(a.Titulo).SetBold().SetFontColor(Oscuro);
                t.Style.Alignment.Indent = 1; t.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                _ws.Row(ra).Height = 24;
                _ws.Range(ra, 11, ra, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                _ws.Range(ra, 11, ra, 18).Style.Border.BottomBorderColor = Borde;
                ra++;
            }
            finDer = Math.Max(ra - 1, h + 3);
            finIzq = Math.Max(finIzq, finDer);
            Caja(fila, L1, finIzq, L2);
            Caja(fila, R1, finIzq, R2);
            fila = finIzq + 2;

            // --- Tiempo promedio por área | Pedidos estancados ---
            if (g.Sla.Count > 0 || g.Estancados.Count > 0)
            {
                Titulo(fila, L1, L2, "Tiempo promedio por área (últimos 30 días)", _p);
                Titulo(fila, R1, R2, "Pedidos estancados ahora", XLColor.FromHtml("#d97706"));
                h = fila + 1;
                CabeceraTabla(h, new (int, int, string, bool)[] { (2, 4, "ÁREA", false), (5, 5, "META", true), (6, 6, "REAL", true), (7, 7, "PROC.", true), (8, 9, "ESTADO", false) });
                int rr = h + 1;
                foreach (var s in g.Sla.Take(12))
                {
                    _ws.Row(rr).Height = FilaPt;
                    Celda(rr, 2, 4, s.Area);
                    var cm = _ws.Cell(rr, 5); cm.Value = s.Meta; cm.Style.NumberFormat.Format = "0\" min\"";
                    var cr = _ws.Cell(rr, 6); cr.Value = s.Real; cr.Style.NumberFormat.Format = "0\" min\""; cr.Style.Font.Bold = true;
                    cr.Style.Font.FontColor = s.Meta > 0 && s.Real > s.Meta * 1.2 ? XLColor.FromHtml("#b91c1c") : XLColor.FromHtml("#15803d");
                    var cp = _ws.Cell(rr, 7); cp.Value = s.Procesados;
                    foreach (var cc in new[] { cm, cr, cp }) { cc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right; cc.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center; }
                    Celda(rr, 8, 9, s.Estado ?? "");
                    _ws.Range(rr, 2, rr, 9).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    _ws.Range(rr, 2, rr, 9).Style.Border.BottomBorderColor = Borde;
                    rr++;
                }
                if (g.Sla.Count == 0) Combinar(h + 1, 2, 9, "Sin datos de tiempos", Gris, italic: true);
                finIzq = Math.Max(rr - 1, h + 3);

                CabeceraTabla(h, new (int, int, string, bool)[] { (11, 12, "PEDIDO", false), (13, 15, "CLIENTE", false), (16, 17, "ÁREA", false), (18, 18, "MIN.", true) });
                int re = h + 1;
                foreach (var e in g.Estancados.Take(12))
                {
                    _ws.Row(re).Height = FilaPt;
                    Celda(re, 11, 12, e.Pedido, bold: true);
                    Celda(re, 13, 15, e.Cliente);
                    Celda(re, 16, 17, e.Area);
                    var cm = _ws.Cell(re, 18); cm.Value = e.Minutos; cm.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    cm.Style.Font.Bold = true; cm.Style.Font.FontColor = XLColor.FromHtml("#b45309"); cm.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    _ws.Range(re, 11, re, 18).Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                    _ws.Range(re, 11, re, 18).Style.Border.BottomBorderColor = Borde;
                    re++;
                }
                if (g.Estancados.Count == 0) Combinar(h + 1, 11, 18, "✓ Ningún pedido estancado", XLColor.FromHtml("#15803d"), bold: true);
                finDer = Math.Max(re - 1, h + 3);
                finIzq = Math.Max(finIzq, finDer);
                Caja(fila, L1, finIzq, L2);
                Caja(fila, R1, finIzq, R2);
            }

            _ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            _ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
            _ws.PageSetup.FitToPages(1, 0);
            _ws.PageSetup.Margins.Left = _ws.PageSetup.Margins.Right = 0.35;
            _ws.PageSetup.Footer.Left.AddText($"{negocio} · Vista gerencial");
            var pie = _ws.PageSetup.Footer.Right;
            pie.AddText("Página ");
            pie.AddText(XLHFPredefinedText.PageNumber);
            pie.AddText(" de ");
            pie.AddText(XLHFPredefinedText.NumberOfPages);
            _ws.SheetView.ZoomScale = 90;
        }

        // ================= Primitivas =================

        private void Titulo(int fila, int c1, int c2, string texto, XLColor acento)
        {
            var r = _ws.Range(fila, c1, fila, c2); r.Merge();
            _ws.Cell(fila, c1).Value = texto;
            r.Style.Font.Bold = true; r.Style.Font.FontSize = 12; r.Style.Font.FontColor = Oscuro;
            r.Style.Fill.BackgroundColor = XLColor.White;
            r.Style.Alignment.Indent = 1; r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            r.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            r.Style.Border.BottomBorderColor = acento;
            _ws.Row(fila).Height = 26;
        }

        private void Caja(int f1, int c1, int f2, int c2)
        {
            var r = _ws.Range(f1, c1, f2, c2);
            r.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            r.Style.Border.OutsideBorderColor = Borde;
        }

        private void CabeceraTabla(int fila, (int c1, int c2, string t, bool der)[] cols)
        {
            foreach (var (c1, c2, t, der) in cols)
            {
                var r = _ws.Range(fila, c1, fila, c2);
                if (c2 > c1) r.Merge();
                _ws.Cell(fila, c1).Value = t;
                r.Style.Font.Bold = true; r.Style.Font.FontSize = 8.5; r.Style.Font.FontColor = Gris;
                r.Style.Fill.BackgroundColor = GrisClaro;
                r.Style.Alignment.Horizontal = der ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
                r.Style.Alignment.Indent = 1;
                r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            _ws.Row(fila).Height = 21;
        }

        private void Celda(int fila, int c1, int c2, string texto, bool bold = false)
        {
            var r = _ws.Range(fila, c1, fila, c2);
            if (c2 > c1) r.Merge();
            _ws.Cell(fila, c1).Value = texto;
            r.Style.Font.Bold = bold;
            r.Style.Alignment.Indent = 1;
            r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        }

        private void Combinar(int fila, int c1, int c2, string texto, XLColor color, bool italic = false, bool bold = false)
        {
            var r = _ws.Range(fila, c1, fila, c2); r.Merge();
            _ws.Cell(fila, c1).Value = texto;
            r.Style.Font.Italic = italic; r.Style.Font.Bold = bold; r.Style.Font.FontColor = color;
            r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }

        private void Texto(int fila, int c1, int c2, string texto, double tam, bool bold, XLColor color, double alto)
        {
            var r = _ws.Range(fila, c1, fila, c2); r.Merge();
            _ws.Cell(fila, c1).Value = texto;
            r.Style.Font.FontSize = tam; r.Style.Font.Bold = bold; r.Style.Font.FontColor = color;
            r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            r.Style.Alignment.Indent = 1;
            _ws.Row(fila).Height = alto;
        }

        /// <summary>Alto en píxeles de un rango de filas (las alturas de Excel van en puntos: 1 pt = 4/3 px).</summary>
        private int AltoPx(int f1, int f2)
        {
            double pt = 0;
            for (int r = f1; r <= f2; r++) pt += _ws.Row(r).Height;
            return (int)Math.Round(pt * 4.0 / 3.0);
        }

        private void Imagen(byte[] png, int fila, int col, int ancho, int alto, int offX, int offY)
        {
            var ms = new MemoryStream(png);
            _streams.Add(ms);
            var pic = _ws.AddPicture(ms);
            pic.MoveTo(_ws.Cell(fila, col), offX, offY);
            pic.WithSize(ancho, alto);
        }

        private static (XLColor fondo, XLColor texto) ColorEstado(string estado)
        {
            var e = estado.ToLowerInvariant();
            if (e.Contains("anul")) return (XLColor.FromHtml("#fee2e2"), XLColor.FromHtml("#991b1b"));
            if (e.Contains("entreg")) return (XLColor.FromHtml("#e2e8f0"), XLColor.FromHtml("#334155"));
            if (e.Contains("listo")) return (XLColor.FromHtml("#dcfce7"), XLColor.FromHtml("#166534"));
            if (e.Contains("proceso")) return (XLColor.FromHtml("#dbeafe"), XLColor.FromHtml("#1e40af"));
            return (XLColor.FromHtml("#fef3c7"), XLColor.FromHtml("#92400e"));
        }

        /// <summary>Mezcla: <paramref name="a"/> con <paramref name="b"/> en proporción <paramref name="haciaB"/> (0 = a, 1 = b).</summary>
        private static XLColor Mezclar(XLColor a, XLColor b, double haciaB)
        {
            int Mix(int x, int y) => (int)Math.Round(x + (y - x) * haciaB);
            return XLColor.FromArgb(Mix(a.Color.R, b.Color.R), Mix(a.Color.G, b.Color.G), Mix(a.Color.B, b.Color.B));
        }
    }
}
