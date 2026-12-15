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
  readonly rol = signal(localStorage.getItem('vulpex_erp_rol') || 'ADMINISTRADOR');
  readonly roles = signal<string[]>([]);
  readonly dictando = signal(false);
  readonly leerRespuestas = signal(localStorage.getItem('vulpex_erp_leer') !== '0');
  private reconocimiento: any = null;
  private textoDictado: string | null = null;

  readonly sugerencias = computed(() => this.info()?.sugerencias ?? []);
  readonly pendientes = computed(() => this.propuestas().filter((p) => p.estado === 'pendiente').length);

  descripcionHerramientas(): string {
    return (this.info()?.herramientas ?? []).map((h) => `${h.nombre}: ${h.descripcion}`).join('\n');
  }

  async ngOnInit(): Promise<void> {
    await this.cargarInfo();
    try {
      const propuestas = await this.servicio.obtenerPropuestas();
      this.propuestas.set(propuestas);
    } catch {
      this.mostrarToast('No se pudo cargar la bandeja de propuestas.');
    }
  }

  private async cargarInfo(): Promise<void> {
    try {
      const info = await this.servicio.obtenerInfo(this.rol());
      this.info.set(info);
      if (info.rol) this.rol.set(info.rol);
      if (info.roles?.length) this.roles.set(info.roles);
    } catch {
      this.mostrarToast('No se pudo cargar la configuración de la demo. ¿Está corriendo el backend?');
    }
  }

  cambiarRol(rol: string): void {
    this.rol.set(rol);
    localStorage.setItem('vulpex_erp_rol', rol);
    void this.cargarInfo();
    this.mostrarToast(`Rol de demo: ${rol}`);
  }

  private disponibleVoz(): boolean {
    return Boolean((window as any).SpeechRecognition || (window as any).webkitSpeechRecognition);
  }

  dictar(): void {
    if (this.enviando()) return;
    if (this.dictando()) {
      this.reconocimiento?.stop();
      return;
    }
    const Reconocimiento = (window as any).SpeechRecognition || (window as any).webkitSpeechRecognition;
    if (!Reconocimiento) {
      this.mostrarToast('El dictado por voz no está disponible en este navegador.');
      return;
    }
    window.speechSynthesis?.cancel();
    this.reconocimiento = new Reconocimiento();
    this.reconocimiento.lang = 'es-PE';
    this.reconocimiento.interimResults = true;
    this.reconocimiento.continuous = false;
    this.textoDictado = null;
    this.dictando.set(true);
    let parcial = '';
    this.reconocimiento.onresult = (evento: any) => {
      parcial = '';
      for (let i = evento.resultIndex; i < evento.results.length; i += 1) {
        parcial += evento.results[i][0].transcript;
        if (evento.results[i].isFinal) this.textoDictado = parcial.trim();
      }
      this.entrada.set(parcial.trim());
    };
    this.reconocimiento.onerror = () => this.mostrarToast('No se pudo usar el micrófono.');
    this.reconocimiento.onend = () => {
      this.dictando.set(false);
      const final = (this.textoDictado || this.entrada() || '').trim();
      this.textoDictado = null;
      if (final) {
        this.entrada.set(final);
        void this.enviar(final);
      }
    };
    try {
      this.reconocimiento.start();
    } catch {
      this.dictando.set(false);
    }
  }

  alternarLectura(): void {
    this.leerRespuestas.update((valor) => !valor);
    localStorage.setItem('vulpex_erp_leer', this.leerRespuestas() ? '1' : '0');
    if (!this.leerRespuestas()) window.speechSynthesis?.cancel();
  }

  private hablar(texto: string): void {
    if (!this.leerRespuestas() || !window.speechSynthesis || !texto.trim()) return;
    window.speechSynthesis.cancel();
    const frase = new SpeechSynthesisUtterance(texto.trim());
    frase.lang = 'es-PE';
    frase.rate = 1.05;
    window.speechSynthesis.speak(frase);
  }

  descargarTablaCsv(tabla: Tabla): void {
    const escapar = (valor: string) => (/[",\n]/.test(valor) ? `"${valor.replace(/"/g, '""')}"` : valor);
    const csv = [tabla.columnas, ...tabla.filas].map((fila) => fila.map(escapar).join(',')).join('\n');
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const enlace = document.createElement('a');
    enlace.href = url;
    enlace.download = `${(tabla.titulo || 'tabla').replace(/[^a-zA-Z0-9áéíóúñ -]/gi, '').trim().replace(/\s+/g, '-').toLowerCase()}.csv`;
    enlace.click();
    URL.revokeObjectURL(url);
  }

  async copiarTabla(tabla: Tabla): Promise<void> {
    const texto = [tabla.columnas.join('\t'), ...tabla.filas.map((fila) => fila.join('\t'))].join('\n');
    try {
      await navigator.clipboard.writeText(texto);
      this.mostrarToast('Tabla copiada al portapapeles.');
    } catch {
      this.mostrarToast('No se pudo copiar la tabla.');
    }
  }

  nuevaConversacion(): void {
    if (this.enviando()) return;
    window.speechSynthesis?.cancel();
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
    window.speechSynthesis?.cancel();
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
      await this.servicio.enviarMensaje(
        mensaje,
        this.conversacionId(),
        (evento) => this.procesarEvento(idAsistente, evento),
        this.rol(),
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
    } else if (evento.tipo === 'fin') {
      if (evento.datos.conversacionId) this.conversacionId.set(evento.datos.conversacionId);
      const mensaje = this.mensajes().find((m) => m.id === id);
      if (mensaje?.texto) this.hablar(mensaje.texto);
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
