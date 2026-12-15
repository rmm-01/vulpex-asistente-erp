export interface InfoAsistente {
  nombre: string;
  version: string;
  modo: string;
  proveedor: string;
  modelo: string;
  sugerencias: string[];
  rol?: string;
  roles?: string[];
  herramientas: { nombre: string; descripcion: string }[];
}

export interface Tabla {
  titulo: string;
  columnas: string[];
  filas: string[][];
}

export interface ItemPropuesta {
  descripcion: string;
  cantidad: number;
  motivo: string;
}

export interface Propuesta {
  id: string;
  titulo: string;
  detalle: string;
  items: ItemPropuesta[];
  estado: 'pendiente' | 'aprobada' | 'rechazada' | string;
  creadaEn: string;
}

export interface HerramientaUso {
  nombre: string;
  estado: 'ejecutando' | 'ok' | 'error';
  mensaje?: string;
}

export interface MensajeChat {
  id: string;
  rol: 'usuario' | 'asistente';
  texto: string;
  herramientas: HerramientaUso[];
  tabla?: Tabla;
  propuesta?: Propuesta;
  error?: string;
  pensando?: boolean;
}

export type EventoAsistente =
  | { tipo: 'inicio'; datos: { conversacionId: string } }
  | { tipo: 'herramienta'; datos: HerramientaUso }
  | { tipo: 'texto'; datos: { delta: string } }
  | { tipo: 'tabla'; datos: Tabla }
  | { tipo: 'propuesta'; datos: Propuesta }
  | { tipo: 'fin'; datos: { conversacionId?: string; texto?: string; herramientas?: string[] } }
  | { tipo: 'error'; datos: { mensaje: string } };
