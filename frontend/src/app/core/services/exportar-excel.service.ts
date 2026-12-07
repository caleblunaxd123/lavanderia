import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { ToastService } from './toast.service';

export type TipoColumnaExcel = 'texto' | 'entero' | 'decimal' | 'moneda' | 'porcentaje' | 'fecha' | 'fechahora';

export interface ColumnaExcel {
  nombre: string;
  tipo?: TipoColumnaExcel;
  /** Agrega una fila TOTAL al pie con la suma de esta columna. */
  total?: boolean;
}

export type CeldaExcel = string | number | boolean | null | undefined;

export interface ExportarExcelOpciones {
  /** Título del reporte (también es el nombre de la hoja). */
  titulo: string;
  /** Línea bajo el título: período, filtros aplicados… */
  subtitulo?: string;
  columnas: ColumnaExcel[];
  /** Una fila por registro, una celda por columna. Porcentaje: en puntos (12.5 = 12,5 %). Fechas: 'yyyy-MM-dd' o 'yyyy-MM-ddTHH:mm'. */
  filas: CeldaExcel[][];
  /** Nombre del archivo sin extensión. */
  archivo: string;
}

export interface IndicadorExcel {
  etiqueta: string;
  valor?: number | null;
  tipo?: 'entero' | 'decimal' | 'moneda' | 'porcentaje';
  /** Si se indica, se muestra este texto en lugar del número (ej. "35 / 120"). */
  texto?: string;
  nota?: string;
}

export interface SeccionExcel {
  titulo: string;
  indicadores?: IndicadorExcel[];
  tabla?: {
    columnas: ColumnaExcel[];
    filas: CeldaExcel[][];
    /** Índice de la columna que lleva barras dentro de las celdas. */
    columnaBarra?: number;
  };
}

export interface ExportarDashboardOpciones {
  titulo: string;
  subtitulo?: string;
  secciones: SeccionExcel[];
  archivo: string;
}

/**
 * Descarga en Excel (.xlsx con diseño: portada, cabecera con la marca, filas alternadas, totales, filtros)
 * la tabla que el usuario está viendo. El formato lo genera el servidor.
 */
@Injectable({ providedIn: 'root' })
export class ExportarExcelService {
  private readonly http = inject(HttpClient);
  private readonly toast = inject(ToastService);

  readonly generando = signal(false);

  /** Descarga la Vista Gerencial con la misma distribución de la pantalla (el servidor dibuja los gráficos). */
  descargarGerencial(cuerpo: unknown, archivo: string): void {
    if (this.generando()) return;
    this.generando.set(true);
    this.http.post(`${environment.apiUrl}/exportar/gerencial`, cuerpo, { responseType: 'blob' }).subscribe({
      next: blob => { this.generando.set(false); guardarArchivo(blob, `${archivo}.xlsx`); },
      error: () => { this.generando.set(false); this.toast.error('No se pudo generar el Excel. Intenta de nuevo.'); }
    });
  }

  /** Descarga el panel principal con la misma distribución de la pantalla de Inicio (el servidor dibuja los gráficos). */
  descargarPanel(cuerpo: unknown, archivo: string): void {
    if (this.generando()) return;
    this.generando.set(true);
    this.http.post(`${environment.apiUrl}/exportar/panel`, cuerpo, { responseType: 'blob' }).subscribe({
      next: blob => { this.generando.set(false); guardarArchivo(blob, `${archivo}.xlsx`); },
      error: () => { this.generando.set(false); this.toast.error('No se pudo generar el Excel. Intenta de nuevo.'); }
    });
  }

  /** Descarga un tablero completo (tarjetas + tablas con barras) en una sola hoja de Excel. */
  descargarDashboard(op: ExportarDashboardOpciones): void {
    if (this.generando()) return;
    this.generando.set(true);
    const cuerpo = {
      titulo: op.titulo,
      subtitulo: op.subtitulo ?? null,
      secciones: op.secciones.map(sec => ({
        titulo: sec.titulo,
        indicadores: (sec.indicadores ?? []).map(i => ({
          etiqueta: i.etiqueta, valor: i.valor ?? null, tipo: i.tipo ?? 'entero', texto: i.texto ?? null, nota: i.nota ?? null
        })),
        tabla: sec.tabla ? {
          columnas: sec.tabla.columnas.map(c => ({ nombre: c.nombre, tipo: c.tipo ?? 'texto', total: !!c.total })),
          filas: sec.tabla.filas.map(f => f.map(v => (v === undefined ? null : v))),
          columnaBarra: sec.tabla.columnaBarra ?? -1
        } : null
      }))
    };
    this.http.post(`${environment.apiUrl}/exportar/dashboard`, cuerpo, { responseType: 'blob' }).subscribe({
      next: blob => { this.generando.set(false); guardarArchivo(blob, `${op.archivo}.xlsx`); },
      error: () => { this.generando.set(false); this.toast.error('No se pudo generar el Excel. Intenta de nuevo.'); }
    });
  }

  descargar(op: ExportarExcelOpciones): void {
    if (op.filas.length === 0) {
      this.toast.advertencia('No hay datos para descargar.');
      return;
    }
    if (this.generando()) return;
    this.generando.set(true);
    const cuerpo = {
      titulo: op.titulo,
      subtitulo: op.subtitulo ?? null,
      columnas: op.columnas.map(c => ({ nombre: c.nombre, tipo: c.tipo ?? 'texto', total: !!c.total })),
      filas: op.filas.map(f => f.map(v => (v === undefined ? null : v)))
    };
    this.http.post(`${environment.apiUrl}/exportar/excel`, cuerpo, { responseType: 'blob' }).subscribe({
      next: blob => { this.generando.set(false); guardarArchivo(blob, `${op.archivo}.xlsx`); },
      error: () => { this.generando.set(false); this.toast.error('No se pudo generar el Excel. Intenta de nuevo.'); }
    });
  }
}

export function guardarArchivo(blob: Blob, nombre: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = nombre;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Texto seguro para nombres de archivo: sin tildes ni símbolos. */
export function nombreArchivo(texto: string): string {
  return texto.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[^a-zA-Z0-9]+/g, '-').replace(/^-|-$/g, '').toLowerCase();
}
