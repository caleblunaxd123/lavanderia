using System.Text.Json;
using Lavanderia.Api.Infrastructure;
using Lavanderia.Api.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace Lavanderia.Api.Controllers;

public class ColumnaExcelRequest
{
    public string Nombre { get; set; } = "";
    /// <summary>texto | entero | decimal | moneda | porcentaje | fecha | fechahora</summary>
    public string Tipo { get; set; } = "texto";
    public bool Total { get; set; }
}

public class ExportarExcelRequest
{
    public string Titulo { get; set; } = "Reporte";
    public string? Subtitulo { get; set; }
    public List<ColumnaExcelRequest> Columnas { get; set; } = new();
    /// <summary>Filas con una celda por columna (texto, número, bool o null). Fechas: "yyyy-MM-dd" o "yyyy-MM-ddTHH:mm".</summary>
    public List<List<JsonElement>> Filas { get; set; } = new();
}

public class IndicadorExcelRequest
{
    public string Etiqueta { get; set; } = "";
    public decimal? Valor { get; set; }
    /// <summary>Formato del valor: entero | decimal | moneda | porcentaje (en puntos: 12.5 = 12,5 %).</summary>
    public string Tipo { get; set; } = "entero";
    /// <summary>Si viene, se muestra este texto en vez del número.</summary>
    public string? Texto { get; set; }
    public string? Nota { get; set; }
}

public class TablaExcelRequest
{
    public List<ColumnaExcelRequest> Columnas { get; set; } = new();
    public List<List<JsonElement>> Filas { get; set; } = new();
    /// <summary>Índice de la columna con barras dentro de las celdas (-1 = ninguna).</summary>
    public int ColumnaBarra { get; set; } = -1;
}

public class SeccionExcelRequest
{
    public string Titulo { get; set; } = "";
    public List<IndicadorExcelRequest> Indicadores { get; set; } = new();
    public TablaExcelRequest? Tabla { get; set; }
}

public class ExportarDashboardRequest
{
    public string Titulo { get; set; } = "Dashboard";
    public string? Subtitulo { get; set; }
    public List<SeccionExcelRequest> Secciones { get; set; } = new();
}

public class PanelStatRequest { public string Etiqueta { get; set; } = ""; public decimal? Valor { get; set; } public string Tipo { get; set; } = "entero"; public string? Delta { get; set; } public int Signo { get; set; } }
public class PanelOrdenRequest { public string Numero { get; set; } = ""; public string Cliente { get; set; } = ""; public string Servicio { get; set; } = ""; public string Estado { get; set; } = ""; public decimal? Total { get; set; } }
public class PanelPuntoRequest { public string Etiqueta { get; set; } = ""; public decimal Valor { get; set; } }
public class PanelServicioRequest { public string Nombre { get; set; } = ""; public decimal Cantidad { get; set; } public decimal? Total { get; set; } }
public class PanelParRequest { public string Etiqueta { get; set; } = ""; public decimal? Valor { get; set; } public string Tipo { get; set; } = "entero"; public string? Texto { get; set; } }
public class PanelAlertaRequest { public string Titulo { get; set; } = ""; public string Detalle { get; set; } = ""; public string Nivel { get; set; } = "informativa"; }
public class PanelAreaRequest { public string Nombre { get; set; } = ""; public int Cantidad { get; set; } }
public class PanelSlaRequest { public string Area { get; set; } = ""; public int Meta { get; set; } public int Real { get; set; } public int Procesados { get; set; } public string? Estado { get; set; } }
public class PanelEstancadoRequest { public string Pedido { get; set; } = ""; public string Cliente { get; set; } = ""; public string Area { get; set; } = ""; public int Minutos { get; set; } }

public class ExportarGerencialRequest
{
    public string Fecha { get; set; } = "";
    public List<PanelStatRequest> Stats { get; set; } = new();
    public List<PanelPuntoRequest> Ventas14 { get; set; } = new();
    public List<PanelPuntoRequest> Metodos { get; set; } = new();
    public List<PanelEstadoRequest> Embudo { get; set; } = new();
    public List<PanelServicioRequest> TopServicios { get; set; } = new();
    public List<PanelParRequest> Hoy { get; set; } = new();
    public List<PanelAlertaRequest> Alertas { get; set; } = new();
    public List<PanelSlaRequest> Sla { get; set; } = new();
    public List<PanelEstancadoRequest> Estancados { get; set; } = new();
}
public class PanelEstadoRequest { public string Estado { get; set; } = ""; public int Cantidad { get; set; } }

public class ExportarPanelRequest
{
    public string Titulo { get; set; } = "Panel principal";
    public string Saludo { get; set; } = "";
    public string Subtitulo { get; set; } = "";
    public string Fecha { get; set; } = "";
    public string Actualizado { get; set; } = "";
    public bool VerFinanzas { get; set; }
    public int EntregadosHoy { get; set; }
    public int EntregadosSemana { get; set; }
    public int EntregadosMes { get; set; }
    public int EntregadosTienda { get; set; }
    public int EntregadosDomicilio { get; set; }
    public List<PanelStatRequest> Stats { get; set; } = new();
    public List<PanelOrdenRequest> Ordenes { get; set; } = new();
    public int VentasDias { get; set; }
    public List<PanelPuntoRequest> Ventas { get; set; } = new();
    public List<PanelServicioRequest> Servicios { get; set; } = new();
    public List<PanelParRequest> ResumenDia { get; set; } = new();
    public List<PanelAlertaRequest> Atencion { get; set; } = new();
    public List<PanelAreaRequest> Areas { get; set; } = new();
    public int? MetaPedidos { get; set; }
    public int? MetaObjetivo { get; set; }
    public List<PanelSlaRequest> Sla { get; set; } = new();
    public List<PanelEstadoRequest> Estados { get; set; } = new();
}

/// <summary>
/// Convierte en un Excel (.xlsx) con diseño la tabla que el usuario está viendo en pantalla
/// (listas filtradas de inventario, servicios, clientes…). No lee datos del servidor: solo les da formato.
/// </summary>
[Route("api/exportar")]
public class ExportarController : TenantAwareControllerBase
{
    private const int MaxFilas = 100_000;
    private const int MaxColumnas = 60;

    private readonly IConfiguracionNegocioRepository _config;
    public ExportarController(IConfiguracionNegocioRepository config) => _config = config;

    [HttpPost("excel")]
    public async Task<IActionResult> Excel([FromBody] ExportarExcelRequest req, CancellationToken ct)
    {
        if (req.Columnas.Count == 0 || req.Columnas.Count > MaxColumnas)
            return BadRequest(new { mensaje = "Columnas inválidas." });
        if (req.Filas.Count > MaxFilas)
            return BadRequest(new { mensaje = $"Demasiadas filas para exportar (máximo {MaxFilas:N0}). Acota el rango de fechas." });

        var columnas = req.Columnas.Select(c => new ColumnaExcel(
            string.IsNullOrWhiteSpace(c.Nombre) ? "—" : c.Nombre.Trim(), ParsearTipo(c.Tipo), c.Total)).ToList();

        var filas = new List<IReadOnlyList<object?>>(req.Filas.Count);
        foreach (var fila in req.Filas)
        {
            var celdas = new object?[columnas.Count];
            for (int c = 0; c < columnas.Count; c++)
                celdas[c] = c < fila.Count ? Convertir(fila[c], columnas[c].Tipo) : null;
            filas.Add(celdas);
        }

        var cfg = await _config.ObtenerAsync(NegocioId, ct);
        var negocio = string.IsNullOrWhiteSpace(cfg?.NombreNegocio) ? "Reporte" : cfg!.NombreNegocio;
        var titulo = string.IsNullOrWhiteSpace(req.Titulo) ? "Reporte" : req.Titulo.Trim();
        var subtitulo = string.IsNullOrWhiteSpace(req.Subtitulo)
            ? $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm}"
            : $"{req.Subtitulo.Trim()}   ·   Generado el {DateTime.Now:dd/MM/yyyy HH:mm}";

        var bytes = ExcelReporte.Construir(negocio, titulo, subtitulo, columnas, filas, cfg?.ColorPrimario);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "reporte.xlsx");
    }

    /// <summary>Excel de la Vista Gerencial, con la misma distribución que la pantalla.</summary>
    [HttpPost("gerencial")]
    public async Task<IActionResult> Gerencial([FromBody] ExportarGerencialRequest r, CancellationToken ct)
    {
        var cfg = await _config.ObtenerAsync(NegocioId, ct);
        var negocio = string.IsNullOrWhiteSpace(cfg?.NombreNegocio) ? "Mi negocio" : cfg!.NombreNegocio;
        var datos = new GerencialDatos(
            r.Fecha,
            r.Stats.Take(4).Select(s => new StatPanel(s.Etiqueta, s.Valor, ParsearTipo(s.Tipo), s.Delta, s.Signo)).ToList(),
            r.Ventas14.Take(31).Select(p => (p.Etiqueta, p.Valor)).ToList(),
            r.Metodos.Take(6).Select(p => (p.Etiqueta, p.Valor)).ToList(),
            r.Embudo.Take(8).Select(e => (e.Estado, e.Cantidad)).ToList(),
            r.TopServicios.Take(10).Select(s => new ServicioPanel(s.Nombre, s.Cantidad, s.Total)).ToList(),
            r.Hoy.Take(10).Select(p => new ParPanel(p.Etiqueta, p.Valor, ParsearTipo(p.Tipo), p.Texto)).ToList(),
            r.Alertas.Take(6).Select(a => new AlertaPanel(a.Titulo, a.Detalle, a.Nivel)).ToList(),
            r.Sla.Take(12).Select(x => new SlaGerencial(x.Area, x.Meta, x.Real, x.Procesados, x.Estado)).ToList(),
            r.Estancados.Take(12).Select(x => new EstancadoGerencial(x.Pedido, x.Cliente, x.Area, x.Minutos)).ToList());
        var bytes = ExcelPanel.ConstruirGerencial(negocio, datos, cfg?.ColorPrimario);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "vista-gerencial.xlsx");
    }

    /// <summary>Excel del panel principal, con la misma distribución que la pantalla de Inicio.</summary>
    [HttpPost("panel")]
    public async Task<IActionResult> Panel([FromBody] ExportarPanelRequest r, CancellationToken ct)
    {
        var cfg = await _config.ObtenerAsync(NegocioId, ct);
        var negocio = string.IsNullOrWhiteSpace(cfg?.NombreNegocio) ? "Mi negocio" : cfg!.NombreNegocio;
        var datos = new PanelDatos(
            string.IsNullOrWhiteSpace(r.Titulo) ? "Panel principal" : r.Titulo.Trim(), r.Saludo, r.Subtitulo, r.Fecha, r.Actualizado, r.VerFinanzas,
            r.EntregadosHoy, r.EntregadosSemana, r.EntregadosMes, r.EntregadosTienda, r.EntregadosDomicilio,
            r.Stats.Take(4).Select(s => new StatPanel(s.Etiqueta, s.Valor, ParsearTipo(s.Tipo), s.Delta, s.Signo)).ToList(),
            r.Ordenes.Take(10).Select(o => new OrdenPanel(o.Numero, o.Cliente, o.Servicio, o.Estado, o.Total)).ToList(),
            r.VentasDias, r.Ventas.Take(120).Select(p => (p.Etiqueta, p.Valor)).ToList(),
            r.Servicios.Take(7).Select(s => new ServicioPanel(s.Nombre, s.Cantidad, s.Total)).ToList(),
            r.ResumenDia.Take(10).Select(p => new ParPanel(p.Etiqueta, p.Valor, ParsearTipo(p.Tipo), p.Texto)).ToList(),
            r.Atencion.Take(8).Select(a => new AlertaPanel(a.Titulo, a.Detalle, a.Nivel)).ToList(),
            r.Areas.Take(12).Select(a => new AreaPanel(a.Nombre, a.Cantidad)).ToList(),
            r.MetaPedidos, r.MetaObjetivo,
            r.Sla.Take(12).Select(s => new SlaPanel(s.Area, s.Meta, s.Real, s.Procesados)).ToList(),
            r.Estados.Take(8).Select(e => new EstadoPanel(e.Estado, e.Cantidad)).ToList());
        var bytes = ExcelPanel.Construir(negocio, datos, cfg?.ColorPrimario);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "panel.xlsx");
    }

    /// <summary>Excel de un tablero: secciones con tarjetas de indicadores y tablas con barras.</summary>
    [HttpPost("dashboard")]
    public async Task<IActionResult> Dashboard([FromBody] ExportarDashboardRequest req, CancellationToken ct)
    {
        if (req.Secciones.Count == 0 || req.Secciones.Count > 40)
            return BadRequest(new { mensaje = "Secciones inválidas." });

        var secciones = new List<SeccionExcel>();
        foreach (var sec in req.Secciones)
        {
            var indicadores = sec.Indicadores.Take(24).Select(i => new IndicadorExcel(
                i.Etiqueta, i.Valor, ParsearTipo(i.Tipo), i.Texto, i.Nota)).ToList();

            TablaExcel? tabla = null;
            if (sec.Tabla is { Columnas.Count: > 0 and <= 8 } t && t.Filas.Count <= 2000)
            {
                var cols = t.Columnas.Select(c => new ColumnaExcel(
                    string.IsNullOrWhiteSpace(c.Nombre) ? "—" : c.Nombre.Trim(), ParsearTipo(c.Tipo), c.Total)).ToList();
                var filas = t.Filas.Select(f =>
                {
                    var celdas = new object?[cols.Count];
                    for (int c = 0; c < cols.Count; c++) celdas[c] = c < f.Count ? Convertir(f[c], cols[c].Tipo) : null;
                    return (IReadOnlyList<object?>)celdas;
                }).ToList();
                tabla = new TablaExcel(cols, filas, t.ColumnaBarra);
            }
            secciones.Add(new SeccionExcel(string.IsNullOrWhiteSpace(sec.Titulo) ? "—" : sec.Titulo.Trim(), indicadores, tabla));
        }

        var cfg = await _config.ObtenerAsync(NegocioId, ct);
        var negocio = string.IsNullOrWhiteSpace(cfg?.NombreNegocio) ? "Reporte" : cfg!.NombreNegocio;
        var titulo = string.IsNullOrWhiteSpace(req.Titulo) ? "Dashboard" : req.Titulo.Trim();
        var subtitulo = string.IsNullOrWhiteSpace(req.Subtitulo)
            ? $"Generado el {DateTime.Now:dd/MM/yyyy HH:mm}"
            : $"{req.Subtitulo.Trim()}   ·   Generado el {DateTime.Now:dd/MM/yyyy HH:mm}";

        var bytes = ExcelDashboard.Construir(negocio, titulo, subtitulo, secciones, cfg?.ColorPrimario);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "dashboard.xlsx");
    }

    private static TipoColumnaExcel ParsearTipo(string? t) => (t ?? "").Trim().ToLowerInvariant() switch
    {
        "entero" => TipoColumnaExcel.Entero,
        "decimal" => TipoColumnaExcel.Decimal,
        "moneda" => TipoColumnaExcel.Moneda,
        "porcentaje" => TipoColumnaExcel.Porcentaje,
        "fecha" => TipoColumnaExcel.Fecha,
        "fechahora" => TipoColumnaExcel.FechaHora,
        _ => TipoColumnaExcel.Texto
    };

    private static object? Convertir(JsonElement e, TipoColumnaExcel tipo)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return null;
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.Number:
                return e.TryGetDecimal(out var d) ? d : e.GetDouble();
            case JsonValueKind.String:
                var s = e.GetString();
                if (string.IsNullOrWhiteSpace(s)) return null;
                if ((tipo == TipoColumnaExcel.Fecha || tipo == TipoColumnaExcel.FechaHora)
                    && DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var dt))
                    return tipo == TipoColumnaExcel.Fecha ? dt.Date : dt;
                return s;
            default:
                return e.ToString();
        }
    }
}
