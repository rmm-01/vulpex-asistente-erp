import { Injectable } from '@angular/core';
import { EventoAsistente, InfoAsistente, Propuesta } from './models';

@Injectable({ providedIn: 'root' })
export class AsistenteService {
  async obtenerInfo(rol = 'ADMINISTRADOR'): Promise<InfoAsistente> {
    const respuesta = await fetch(`/api/info?rol=${encodeURIComponent(rol)}`);
    if (!respuesta.ok) throw new Error('No se pudo cargar la información del asistente.');
    return (await respuesta.json()) as InfoAsistente;
  }

  async obtenerPropuestas(): Promise<Propuesta[]> {
    const respuesta = await fetch('/api/propuestas');
    if (!respuesta.ok) throw new Error('No se pudo cargar la bandeja de propuestas.');
    const datos = (await respuesta.json()) as { propuestas: Propuesta[] };
    return datos.propuestas;
  }

  async decidirPropuesta(id: string, decision: 'aprobar' | 'rechazar'): Promise<Propuesta> {
    const respuesta = await fetch(`/api/propuestas/${encodeURIComponent(id)}/decidir`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ decision }),
    });
    const datos = (await respuesta.json()) as { propuesta?: Propuesta; error?: string };
    if (!respuesta.ok || !datos.propuesta) {
      throw new Error(datos.error ?? 'No se pudo procesar la propuesta.');
    }
    return datos.propuesta;
  }

  async enviarMensaje(
    mensaje: string,
    conversacionId: string | null,
    alEvento: (evento: EventoAsistente) => void,
    rol = 'ADMINISTRADOR',
  ): Promise<void> {
    const respuesta = await fetch('/api/chat', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ mensaje, conversacionId, rol }),
    });
    if (!respuesta.ok || !respuesta.body) {
      throw new Error('No se pudo conectar con el asistente.');
    }

    const lector = respuesta.body.getReader();
    const decodificador = new TextDecoder();
    let restante = '';
    while (true) {
      const { value, done } = await lector.read();
      if (done) break;
      restante += decodificador.decode(value, { stream: true });
      let indice: number;
      while ((indice = restante.indexOf('\n\n')) >= 0) {
        const bloque = restante.slice(0, indice);
        restante = restante.slice(indice + 2);
        this.procesarBloque(bloque, alEvento);
      }
    }
    if (restante.trim()) this.procesarBloque(restante, alEvento);
  }

  private procesarBloque(bloque: string, alEvento: (evento: EventoAsistente) => void): void {
    let tipo = 'message';
    const datos: string[] = [];
    for (const linea of bloque.split(/\r?\n/)) {
      if (linea.startsWith('event:')) tipo = linea.slice(6).trim();
      else if (linea.startsWith('data:')) datos.push(linea.slice(5).trim());
    }
    if (!datos.length) return;
    try {
      const payload = JSON.parse(datos.join('\n'));
      alEvento({ tipo, datos: payload } as EventoAsistente);
    } catch {
      // Ignora bloques SSE malformados sin cortar el streaming.
    }
  }
}
