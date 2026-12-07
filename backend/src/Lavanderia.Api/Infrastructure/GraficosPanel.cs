using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.Versioning;

namespace Lavanderia.Api.Infrastructure;

/// <summary>
/// Dibuja los gráficos del panel (curva de ventas y dona de servicios) como imágenes PNG para pegarlas
/// en el Excel. Se dibujan al doble de tamaño y el Excel las reduce, para que se vean nítidas.
/// </summary>
[SupportedOSPlatform("windows")]
public static class GraficosPanel
{
    private static readonly CultureInfo Es = new("es-PE");
    private const string Fuente = "Segoe UI";

    public static byte[] Linea(IReadOnlyList<(string etiqueta, decimal valor)> serie, Color color, int ancho, int alto)
    {
        using var bmp = new Bitmap(ancho, alto);
        using var g = Preparar(bmp);
        g.Clear(Color.White);

        const int mIzq = 92, mDer = 36, mSup = 44, mInf = 62;
        var area = new Rectangle(mIzq, mSup, ancho - mIzq - mDer, alto - mSup - mInf);
        var max = serie.Count == 0 ? 1m : serie.Max(p => p.valor);
        var techo = MaximoBonito((double)Math.Max(max, 1m));
        using var fEje = new Font(Fuente, 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var bTexto = new SolidBrush(Color.FromArgb(100, 116, 139));
        using var pGrid = new Pen(Color.FromArgb(226, 232, 240), 2) { DashStyle = DashStyle.Dash };

        // Rejilla + etiquetas del eje Y
        const int ticks = 4;
        for (int i = 0; i <= ticks; i++)
        {
            float y = area.Bottom - area.Height * i / (float)ticks;
            g.DrawLine(pGrid, area.Left, y, area.Right, y);
            var txt = Abreviar(techo * i / ticks);
            var tam = g.MeasureString(txt, fEje);
            g.DrawString(txt, fEje, bTexto, area.Left - tam.Width - 10, y - tam.Height / 2);
        }

        if (serie.Count == 0 || max <= 0)
        {
            using var fv = new Font(Fuente, 22f, FontStyle.Regular, GraphicsUnit.Pixel);
            const string vacio = "Sin ventas en este periodo";
            var t = g.MeasureString(vacio, fv);
            g.DrawString(vacio, fv, bTexto, area.Left + (area.Width - t.Width) / 2, area.Top + (area.Height - t.Height) / 2);
            return Png(bmp);
        }

        // Puntos
        int n = serie.Count;
        var pts = new PointF[n];
        for (int i = 0; i < n; i++)
        {
            float x = n == 1 ? area.Left + area.Width / 2f : area.Left + area.Width * i / (float)(n - 1);
            float y = area.Bottom - (float)((double)serie[i].valor / techo) * area.Height;
            pts[i] = new PointF(x, y);
        }

        // Área con degradado bajo la curva
        using (var path = new GraphicsPath())
        {
            if (n >= 3) path.AddCurve(pts, 0.22f); else path.AddLines(pts.Length == 1 ? new[] { pts[0], pts[0] } : pts);
            var cierre = new GraphicsPath();
            cierre.AddPath(path, false);
            cierre.AddLine(pts[n - 1].X, pts[n - 1].Y, pts[n - 1].X, area.Bottom);
            cierre.AddLine(pts[n - 1].X, area.Bottom, pts[0].X, area.Bottom);
            cierre.CloseFigure();
            using var grad = new LinearGradientBrush(new Rectangle(area.Left, area.Top, area.Width, area.Height + 1),
                Color.FromArgb(120, color), Color.FromArgb(6, color), LinearGradientMode.Vertical);
            g.SetClip(area);
            g.FillPath(grad, cierre);
            g.ResetClip();
            cierre.Dispose();

            using var linea = new Pen(color, 5) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.SetClip(new Rectangle(area.Left - 8, area.Top - 20, area.Width + 16, area.Height + 24));
            g.DrawPath(linea, path);
            g.ResetClip();
        }

        // Puntos y valor del pico
        if (n <= 31)
        {
            using var bPunto = new SolidBrush(Color.White);
            using var pPunto = new Pen(color, 4);
            float r = n <= 14 ? 7f : 4.5f;
            foreach (var p in pts)
            {
                g.FillEllipse(bPunto, p.X - r, p.Y - r, r * 2, r * 2);
                g.DrawEllipse(pPunto, p.X - r, p.Y - r, r * 2, r * 2);
            }
        }
        int iMax = 0;
        for (int i = 1; i < n; i++) if (serie[i].valor > serie[iMax].valor) iMax = i;
        using (var fPico = new Font(Fuente, 19f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var bPico = new SolidBrush(color))
        {
            var txt = "S/ " + serie[iMax].valor.ToString("#,##0", Es);
            var tam = g.MeasureString(txt, fPico);
            float tx = Math.Min(Math.Max(pts[iMax].X - tam.Width / 2, area.Left), area.Right - tam.Width + 20);
            g.DrawString(txt, fPico, bPico, tx, Math.Max(2, pts[iMax].Y - tam.Height - 10));
        }

        // Etiquetas del eje X (máx. ~7)
        int paso = Math.Max(1, (int)Math.Ceiling(n / 7.0));
        for (int i = 0; i < n; i++)
        {
            if (i % paso != 0 && i != n - 1) continue;
            var t = serie[i].etiqueta;
            var tam = g.MeasureString(t, fEje);
            float x = Math.Min(Math.Max(pts[i].X - tam.Width / 2, 0), ancho - tam.Width);
            g.DrawString(t, fEje, bTexto, x, area.Bottom + 14);
        }
        return Png(bmp);
    }

    public static byte[] Barras(IReadOnlyList<(string etiqueta, decimal valor)> serie, Color color, int ancho, int alto)
    {
        using var bmp = new Bitmap(ancho, alto);
        using var g = Preparar(bmp);
        g.Clear(Color.White);

        const int mIzq = 92, mDer = 30, mSup = 48, mInf = 62;
        var area = new Rectangle(mIzq, mSup, ancho - mIzq - mDer, alto - mSup - mInf);
        var max = serie.Count == 0 ? 1m : serie.Max(p => p.valor);
        var techo = MaximoBonito((double)Math.Max(max, 1m));
        using var fEje = new Font(Fuente, 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var bTexto = new SolidBrush(Color.FromArgb(100, 116, 139));
        using var pGrid = new Pen(Color.FromArgb(226, 232, 240), 2) { DashStyle = DashStyle.Dash };
        const int ticks = 4;
        for (int i = 0; i <= ticks; i++)
        {
            float y = area.Bottom - area.Height * i / (float)ticks;
            g.DrawLine(pGrid, area.Left, y, area.Right, y);
            var txt = Abreviar(techo * i / ticks);
            var tam = g.MeasureString(txt, fEje);
            g.DrawString(txt, fEje, bTexto, area.Left - tam.Width - 10, y - tam.Height / 2);
        }
        if (serie.Count == 0 || max <= 0)
        {
            using var fv = new Font(Fuente, 22f, FontStyle.Regular, GraphicsUnit.Pixel);
            const string vacio = "Sin ventas en este periodo";
            var t = g.MeasureString(vacio, fv);
            g.DrawString(vacio, fv, bTexto, area.Left + (area.Width - t.Width) / 2, area.Top + (area.Height - t.Height) / 2);
            return Png(bmp);
        }
        int n = serie.Count;
        float paso = area.Width / (float)n;
        float anchoBarra = Math.Min(70f, paso * 0.62f);
        using var fVal = new Font(Fuente, 16f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bTxtVal = new SolidBrush(Color.FromArgb(51, 65, 85));
        for (int i = 0; i < n; i++)
        {
            float x = area.Left + paso * i + (paso - anchoBarra) / 2f;
            float h = (float)((double)serie[i].valor / techo) * area.Height;
            bool ultima = i == n - 1;
            var c = ultima ? color : Color.FromArgb(185, color);
            if (h > 0.5f)
            {
                using var path = new GraphicsPath();
                float r = Math.Min(10f, anchoBarra / 2f);
                var rect = new RectangleF(x, area.Bottom - h, anchoBarra, h);
                if (h > r * 2)
                {
                    path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
                    path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
                    path.AddLine(rect.Right, rect.Y + r, rect.Right, rect.Bottom);
                    path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
                    path.CloseFigure();
                }
                else path.AddRectangle(rect);
                using var br = new SolidBrush(c);
                g.FillPath(br, path);
                if (serie[i].valor > 0)
                {
                    var txt = serie[i].valor.ToString("#,##0", Es);
                    var tam = g.MeasureString(txt, fVal);
                    if (anchoBarra + 14 >= tam.Width)
                        g.DrawString(txt, fVal, bTxtVal, x + (anchoBarra - tam.Width) / 2f, area.Bottom - h - tam.Height - 2);
                }
            }
            var et = serie[i].etiqueta;
            var te = g.MeasureString(et, fEje);
            if (te.Width <= paso + 6 || i % 2 == 0 || ultima)
                g.DrawString(et, fEje, bTexto, area.Left + paso * i + (paso - te.Width) / 2f, area.Bottom + 12);
        }
        return Png(bmp);
    }

    public static byte[] Dona(IReadOnlyList<(string nombre, decimal valor)> items, IReadOnlyList<Color> colores,
        int lado, string centroValor, string centroEtiqueta)
    {
        using var bmp = new Bitmap(lado, lado);
        using var g = Preparar(bmp);
        g.Clear(Color.White);

        float margen = lado * 0.06f;
        var rect = new RectangleF(margen, margen, lado - margen * 2, lado - margen * 2);
        float total = (float)items.Sum(i => Math.Max(0, i.valor));
        if (total <= 0)
        {
            using var pVacio = new Pen(Color.FromArgb(226, 232, 240), lado * 0.16f);
            g.DrawEllipse(pVacio, rect.X + lado * 0.08f, rect.Y + lado * 0.08f, rect.Width - lado * 0.16f, rect.Height - lado * 0.16f);
        }
        else
        {
            float inicio = -90f;
            for (int i = 0; i < items.Count; i++)
            {
                float barrido = 360f * (float)items[i].valor / total;
                if (barrido <= 0) continue;
                using var br = new SolidBrush(colores[i % colores.Count]);
                g.FillPie(br, Rectangle.Round(rect), inicio, Math.Max(0.5f, barrido - (items.Count > 1 ? 1.8f : 0)));
                inicio += barrido;
            }
            float hueco = lado * 0.165f;
            using var blanco = new SolidBrush(Color.White);
            g.FillEllipse(blanco, rect.X + hueco, rect.Y + hueco, rect.Width - hueco * 2, rect.Height - hueco * 2);
        }

        using var fVal = new Font(Fuente, lado * 0.082f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fEti = new Font(Fuente, lado * 0.05f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var bVal = new SolidBrush(Color.FromArgb(15, 23, 42));
        using var bEti = new SolidBrush(Color.FromArgb(100, 116, 139));
        var tv = g.MeasureString(centroValor, fVal);
        var te = g.MeasureString(centroEtiqueta, fEti);
        float cy = lado / 2f - (tv.Height + te.Height) / 2f;
        g.DrawString(centroValor, fVal, bVal, (lado - tv.Width) / 2f, cy);
        g.DrawString(centroEtiqueta, fEti, bEti, (lado - te.Width) / 2f, cy + tv.Height - 4);
        return Png(bmp);
    }

    // ===== Utilidades =====

    private static Graphics Preparar(Bitmap bmp)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        return g;
    }

    private static byte[] Png(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static string Abreviar(double v) =>
        v >= 1_000_000 ? (v / 1_000_000).ToString("0.#", Es) + " M"
        : v >= 10_000 ? (v / 1_000).ToString("0.#", Es) + " k"
        : v.ToString("#,##0", Es);

    private static double MaximoBonito(double v)
    {
        if (v <= 0) return 1;
        var pot = Math.Pow(10, Math.Floor(Math.Log10(v)));
        var n = v / pot;
        var paso = n <= 1 ? 1 : n <= 2 ? 2 : n <= 2.5 ? 2.5 : n <= 5 ? 5 : 10;
        return paso * pot;
    }
}
