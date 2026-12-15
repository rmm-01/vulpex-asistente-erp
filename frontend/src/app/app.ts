import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { AsistenteService } from './asistente.service';
import { EventoAsistente, InfoAsistente, MensajeChat, Propuesta, Tabla } from './models';

@Component({
  selector: 'app-root',
  imports: [],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App implements OnInit {
  private readonly servicio = inject(AsistenteService);
  private readonly scroller = viewChild<ElementRef<HTMLDivElement>>('scroller');
  private contador = 0;
  private temporizadorToast: ReturnType<typeof setTimeout> | null = null;

  readonly info = signal<InfoAsistente | null>(null);
  readonly mensajes = signal<MensajeChat[]>([]);
  readonly propuestas = signal<Propuesta[]>([]);
  readonly conversacionId = signal<string | null>(null);
  readonly enviando = signal(false);
  readonly bandejaAbierta = signal(false);
  readonly decidiendoId = signal<string | null>(null);
  readonly entrada = signal('');
  readonly toast = signal<string | null>(null);

  readonly sugerencias = computed(() => this.info()?.sugerencias ?? []);
  readonly pendientes = computed(() => this.propuestas().filter((p) => p.estado === 'pendiente').length);

  descripcionHerramientas(): string {
    return (this.info()?.herramientas ?? []).map((h) => `${h.nombre}: ${h.descripcion}`).join('\n');
  }

  async ngOnInit(): Promise<void> {
    try {
      const [info, propuestas] = await Promise.all([this.servicio.obtenerInfo(), this.servicio.obtenerPropuestas()]);
      this.info.set(info);
      this.propuestas.set(propuestas);
    } catch {
      this.mostrarToast('No se pudo cargar la configuración de la demo. ¿Está corriendo el backend?');
    }
  }

  nuevaConversacion(): void {
    if (this.enviando()) return;
    this.mensajes.set([]);
    this.conversacionId.set(null);
    this.entrada.set('');
  }

  alEscribir(evento: Event): void {
    const objetivo = evento.target as HTMLTextAreaElement;
    this.entrada.set(objetivo.value);
    objetivo.style.height = 'auto';
    objetivo.style.height = `${Math.min(objetivo.scrollHeight, 130)}px`;
  }

  alPresionarTecla(evento: KeyboardEvent): void {
    if (evento.key === 'Enter' && !evento.shiftKey && !evento.isComposing) {
      evento.preventDefault();
      void this.enviar();
    }
  }

  enviarPorFormulario(evento: Event): void {
    evento.preventDefault();
    void this.enviar();
  }

  async enviar(texto?: string): Promise<void> {
    const mensaje = (texto ?? this.entrada()).trim();
    if (!mensaje || this.enviando()) return;
    this.entrada.set('');
    this.enviando.set(true);
    this.desplazar();

    const idUsuario = this.siguienteId();
    const idAsistente = this.siguienteId();
    this.mensajes.update((lista) => [
      ...lista,
      { id: idUsuario, rol: 'usuario', texto: mensaje, herramientas: [] },
      { id: idAsistente, rol: 'asistente', texto: '', herramientas: [], pensando: true },
    ]);

    try {
      await this.servicio.enviarMensaje(mensaje, this.conversacionId(), (evento) =>
        this.procesarEvento(idAsistente, evento),
      );
    } catch {
      this.actualizarMensaje(idAsistente, (m) => ({
        ...m,
        pensando: false,
        error: 'No pude conectar con el backend. Verifica que la API esté corriendo.',
      }));
    } finally {
      this.actualizarMensaje(idAsistente, (m) => ({ ...m, pensando: false }));
      this.enviando.set(false);
      this.desplazar();
    }
  }

  private procesarEvento(id: string, evento: EventoAsistente): void {
    if (evento.tipo === 'inicio') {
      this.conversacionId.set(evento.datos.conversacionId);
    } else if (evento.tipo === 'herramienta') {
      const datos = evento.datos;
      this.actualizarMensaje(id, (m) => {
        if (datos.estado === 'ejecutando') {
          return { ...m, herramientas: [...m.herramientas, datos] };
        }
        let actualizada = false;
        const herramientas = m.herramientas.map((h) => {
          if (!actualizada && h.nombre === datos.nombre && h.estado === 'ejecutando') {
            actualizada = true;
            return datos;
          }
          return h;
        });
        return { ...m, herramientas: actualizada ? herramientas : [...herramientas, datos] };
      });
    } else if (evento.tipo === 'texto') {
      this.actualizarMensaje(id, (m) => ({ ...m, texto: m.texto + evento.datos.delta }));
    } else if (evento.tipo === 'tabla') {
      const tabla: Tabla = evento.datos;
      this.actualizarMensaje(id, (m) => ({ ...m, tabla }));
    } else if (evento.tipo === 'propuesta') {
      const propuesta = evento.datos;
      this.actualizarMensaje(id, (m) => ({ ...m, propuesta }));
      this.propuestas.update((lista) => [propuesta, ...lista.filter((p) => p.id !== propuesta.id)]);
    } else if (evento.tipo === 'error') {
      this.actualizarMensaje(id, (m) => ({ ...m, error: evento.datos.mensaje }));
    } else if (evento.tipo === 'fin' && evento.datos.conversacionId) {
      this.conversacionId.set(evento.datos.conversacionId);
    }
    this.desplazar();
  }

  async decidir(propuesta: Propuesta, decision: 'aprobar' | 'rechazar'): Promise<void> {
    if (this.decidiendoId()) return;
    this.decidiendoId.set(propuesta.id);
    try {
      const actualizada = await this.servicio.decidirPropuesta(propuesta.id, decision);
      this.propuestas.update((lista) => lista.map((p) => (p.id === actualizada.id ? actualizada : p)));
      this.mensajes.update((lista) =>
        lista.map((m) => (m.propuesta?.id === actualizada.id ? { ...m, propuesta: actualizada } : m)),
      );
      this.mostrarToast(
        actualizada.estado === 'aprobada' ? 'Propuesta aprobada (demo, sin acción real).' : 'Propuesta rechazada.',
      );
    } catch {
      this.mostrarToast('No se pudo procesar la propuesta.');
    } finally {
      this.decidiendoId.set(null);
    }
  }

  private actualizarMensaje(id: string, cambio: (m: MensajeChat) => MensajeChat): void {
    this.mensajes.update((lista) => lista.map((m) => (m.id === id ? cambio(m) : m)));
  }

  private siguienteId(): string {
    this.contador += 1;
    return `m-${this.contador}`;
  }

  private desplazar(): void {
    setTimeout(() => {
      const elemento = this.scroller()?.nativeElement;
      if (elemento) elemento.scrollTop = elemento.scrollHeight;
    }, 0);
  }

  private mostrarToast(texto: string): void {
    this.toast.set(texto);
    if (this.temporizadorToast) clearTimeout(this.temporizadorToast);
    this.temporizadorToast = setTimeout(() => this.toast.set(null), 3200);
  }
}
