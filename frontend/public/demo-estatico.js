/*
 * Demo estática para GitHub Pages (y para probar sin backend con ?demo=1).
 * Intercepta las llamadas /api/* del frontend y simula el backend en el navegador:
 * info, bandeja de propuestas, decisión y chat por streaming SSE con datos ficticios.
 */
(function () {
  'use strict';

  const esGitHubPages = /(^|\.)github\.io$/i.test(location.hostname);
  const forzarDemo = new URLSearchParams(location.search).get('demo') === '1' || location.protocol === 'file:';
  if (!esGitHubPages && !forzarDemo) return;

  const HERRAMIENTAS = [
    ['ventas_por_periodo', 'Ventas por periodo'],
    ['cuentas_por_cobrar', 'Cuentas por cobrar'],
    ['stock_critico', 'Productos con stock crítico'],
    ['equipos_taller', 'Equipos en taller'],
    ['ordenes_por_vencer', 'Órdenes de compra por vencer'],
    ['compras_pendientes', 'Órdenes de compra pendientes'],
    ['requerimientos_pendientes', 'Requerimientos pendientes'],
    ['describir_tablas', 'Describe las tablas disponibles'],
    ['consultar_sql', 'Consulta SQL de solo lectura'],
    ['proponer_reposicion', 'Propone reposición de stock'],
    ['proponer_requerimiento', 'Propone requerimiento de compra'],
  ];

  const ROLES = ['ADMINISTRADOR', 'GERENCIA', 'VENTAS', 'ALMACEN', 'LOGISTICA'];
  const PERMISOS = {
    VENTAS: ['ventas_por_periodo', 'cuentas_por_cobrar', 'stock_critico', 'describir_tablas', 'consultar_sql'],
    ALMACEN: [
      'stock_critico', 'equipos_taller', 'ordenes_por_vencer', 'compras_pendientes',
      'proponer_reposicion', 'proponer_requerimiento', 'describir_tablas', 'consultar_sql',
    ],
    LOGISTICA: [
      'stock_critico', 'equipos_taller', 'ordenes_por_vencer', 'compras_pendientes',
      'requerimientos_pendientes', 'proponer_reposicion', 'proponer_requerimiento',
      'describir_tablas', 'consultar_sql',
    ],
  };

  const SUGERENCIAS = [
    '¿Cuánto vendimos este mes?',
    '¿Qué productos tienen stock crítico?',
    '¿Cuánto nos deben los clientes?',
    '¿Qué órdenes de compra están pendientes?',
    '¿Qué requerimientos están pendientes?',
    'Genera una propuesta para reponer stock',
    'Genera una propuesta de requerimiento de compra',
  ];

  const propuestas = [];
  let secuenciaPropuesta = 0;
  let secuenciaConversacion = 0;

  function normalizar(valor) {
    return String(valor || '')
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .toLowerCase()
      .trim();
  }

  function rolNormalizado(rol) {
    const clave = String(rol || '').trim().toUpperCase();
    return ROLES.includes(clave) ? clave : 'ADMINISTRADOR';
  }

  function permite(rol, herramienta) {
    const r = rolNormalizado(rol);
    if (r === 'ADMINISTRADOR' || r === 'GERENCIA') return true;
    return (PERMISOS[r] || []).includes(herramienta);
  }

  function fechaIso(dias) {
    const d = new Date();
    d.setDate(d.getDate() + dias);
    return d.toISOString().slice(0, 10);
  }

  function json(datos, status = 200) {
    return new Response(JSON.stringify(datos), {
      status,
      headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' },
    });
  }

  function obtenerRuta(input) {
    const url = typeof input === 'string' ? input : input && input.url ? input.url : String(input);
    try {
      return new URL(url, location.href);
    } catch {
      return new URL(url, location.origin);
    }
  }

  async function leerCuerpo(input, init) {
    try {
      if (init && init.body) return JSON.parse(init.body);
      if (input && typeof input !== 'string' && typeof input.json === 'function') return await input.json();
    } catch {
      // Cuerpo vacío o inválido: se trata como objeto vacío.
    }
    return {};
  }

  function infoAsistente(rolConsulta) {
    const rol = rolNormalizado(rolConsulta);
    return {
      nombre: 'Vulpex Asistente ERP',
      version: '1.0.0',
      modo: 'demo',
      proveedor: 'demo',
      modelo: 'demo-local',
      rol,
      roles: ROLES,
      sugerencias: SUGERENCIAS,
      herramientas: HERRAMIENTAS.filter(([nombre]) => permite(rol, nombre)).map(([nombre, descripcion]) => ({ nombre, descripcion })),
    };
  }

  function crearPropuesta(titulo, detalle, items) {
    secuenciaPropuesta += 1;
    const propuesta = {
      id: `P-${String(secuenciaPropuesta).padStart(4, '0')}`,
      titulo,
      detalle,
      items,
      estado: 'pendiente',
      creadaEn: new Date().toISOString(),
    };
    propuestas.unshift(propuesta);
    return propuesta;
  }

  function tabla(titulo, columnas, filas) {
    return { titulo, columnas, filas };
  }

  function redactar(mensaje, rol) {
    const consulta = normalizar(mensaje);
    if (!consulta || /^(hola|ayuda|que puedes|que sabes|buenas|buenos dias)/.test(consulta)) {
      return { texto: 'Soy un asistente de demostración. Puedo consultar ventas del mes, cuentas por cobrar, stock crítico, equipos en taller, órdenes y requerimientos pendientes, describir tablas y preparar propuestas de reposición o de requerimiento de compra. Prueba con: «¿Cuánto vendimos este mes?»' };
    }

    let herramienta = null;
    if (/requerimiento|solicitud de compra/.test(consulta)) {
      if (/pendiente|por aprobar|cola/.test(consulta)) herramienta = 'requerimientos_pendientes';
      else if (/propuesta|genera|generar|crea|crear|solicita|solicitar/.test(consulta)) herramienta = 'proponer_requerimiento';
    } else if (/cuentas?.{0,15}cobrar|cobranza|por cobrar|saldo pendiente|nos deben|deuda/.test(consulta)) {
      herramienta = 'cuentas_por_cobrar';
    } else if (/compras?.{0,20}pendiente|ordenes?.{0,20}pendiente|por recibir/.test(consulta)) {
      herramienta = 'compras_pendientes';
    } else if (/propuesta.{0,35}(reponer|reposicion|stock)|reponer|reposicion/.test(consulta)) {
      herramienta = 'proponer_reposicion';
    } else if (/\b(orden|ordenes|oc-\d+|vence|vencen|vencimiento|por vencer)\b/.test(consulta)) {
      herramienta = 'ordenes_por_vencer';
    } else if (/venta|vend|ingreso|factur/.test(consulta)) {
      herramienta = 'ventas_por_periodo';
    } else if (/stock|inventario|almacen|critico|minimo/.test(consulta)) {
      herramienta = 'stock_critico';
    } else if (/equipo|taller|mantenimiento|reparacion|flota|vehiculo|averi/.test(consulta)) {
      herramienta = 'equipos_taller';
    } else if (/tabla|esquema|estructura|columnas/.test(consulta)) {
      herramienta = 'describir_tablas';
    }

    if (!herramienta) {
      return { texto: 'No reconocí esa consulta en el motor de demostración. Prueba con ventas, stock crítico, cuentas por cobrar, compras, requerimientos o pide una propuesta.' };
    }
    if (!permite(rol, herramienta)) {
      return { texto: 'Tu rol no tiene permiso para esa consulta. Prueba con otra pregunta o cambia de rol en la demo.' };
    }

    if (herramienta === 'ventas_por_periodo') {
      return {
        herramienta,
        texto: 'En Noviembre 2026 las ventas suman 184,250 USD en 3 líneas.',
        tabla: tabla('Ventas por línea · Noviembre 2026', ['Línea', 'Zona', 'Ingresos (USD)'], [
          ['Línea A', 'Norte', '74,200'],
          ['Línea B', 'Centro', '58,650'],
          ['Línea C', 'Sur', '51,400'],
        ]),
      };
    }
    if (herramienta === 'stock_critico') {
      return {
        herramienta,
        texto: 'Hay 4 productos por debajo del stock mínimo. Los más urgentes son Filtro hidráulico 120 y Rodamiento SKF 6208.',
        tabla: tabla('Stock crítico', ['Producto', 'Almacén', 'Stock', 'Mínimo'], [
          ['Filtro hidráulico 120', 'Almacén Central', '4', '12'],
          ['Aceite 15W-40 (balde)', 'Almacén Mina', '6', '20'],
          ['Rodamiento SKF 6208', 'Almacén Central', '2', '10'],
          ['Electrodo E6013 (kg)', 'Almacén Planta', '18', '50'],
        ]),
      };
    }
    if (herramienta === 'cuentas_por_cobrar') {
      return {
        herramienta,
        texto: 'Hay 4 comprobantes con saldo por cobrar por un total de 8,120.50 USD.',
        tabla: tabla('Cuentas por cobrar', ['Cliente', 'Documento', 'Saldo (USD)'], [
          ['Minera Andina S.A.', 'F001-0001286', '786.20'],
          ['Constructora Litoral S.A.C.', 'F001-0001291', '2,490.00'],
          ['Servicios Industriales Delta S.A.', 'F001-0001302', '2,900.00'],
          ['Agroindustrial Sur E.I.R.L.', 'B001-0000421', '1,944.30'],
        ]),
      };
    }
    if (herramienta === 'compras_pendientes') {
      return {
        herramienta,
        texto: 'Hay 3 órdenes de compra pendientes por un total de 26,300 USD.',
        tabla: tabla('Órdenes de compra pendientes', ['Orden', 'Proveedor', 'Monto (USD)', 'Vencimiento'], [
          ['OC-2045', 'Proveedor Norte', '12,400', fechaIso(2)],
          ['OC-2047', 'Proveedor Sur', '8,300', fechaIso(5)],
          ['OC-2051', 'Proveedor Centro', '5,600', fechaIso(12)],
        ]),
      };
    }
    if (herramienta === 'requerimientos_pendientes') {
      return {
        herramienta,
        texto: 'Hay 2 requerimientos pendientes por un total de 6,550 USD.',
        tabla: tabla('Requerimientos pendientes', ['Número', 'Descripción', 'Área', 'Monto (USD)'], [
          ['REQ-0002', 'Equipo de protección personal nueva cuadrilla', 'Seguridad', '2,450'],
          ['REQ-0003', 'Reactivos de laboratorio para campaña de muestras', 'Laboratorio', '4,100'],
        ]),
      };
    }
    if (herramienta === 'ordenes_por_vencer') {
      return {
        herramienta,
        texto: 'Hay 2 órdenes de compra pendientes que vencen en los próximos 7 días: OC-2045 (Proveedor Norte) y OC-2047 (Proveedor Sur).',
        tabla: tabla('Órdenes por vencer', ['Orden', 'Proveedor', 'Vencimiento', 'Monto (USD)'], [
          ['OC-2045', 'Proveedor Norte', fechaIso(2), '12,400'],
          ['OC-2047', 'Proveedor Sur', fechaIso(5), '8,300'],
        ]),
      };
    }
    if (herramienta === 'equipos_taller') {
      return {
        herramienta,
        texto: 'Hay 3 equipos en taller. El de más días es Excavadora 03 (6 días).',
        tabla: tabla('Equipos en taller', ['Equipo', 'Línea', 'Días en taller'], [
          ['Excavadora 03', 'Movimiento de tierras', '6'],
          ['Camión volquete 12', 'Transporte', '3'],
          ['Cargador frontal 07', 'Planta', '1'],
        ]),
      };
    }
    if (herramienta === 'describir_tablas') {
      return {
        herramienta,
        texto: 'Estas son las tablas disponibles en la base de demostración.',
        tabla: tabla('Tablas disponibles', ['Tabla', 'Descripción'], [
          ['clientes', 'Clientes y documentos'],
          ['productos', 'Catálogo y stock mínimo'],
          ['pedidos_venta', 'Pedidos y líneas de venta'],
          ['cuentas_por_cobrar', 'Saldos pendientes de cobro'],
          ['ordenes_compra', 'Órdenes de compra y vencimientos'],
          ['requerimientos', 'Solicitudes de compra por área'],
          ['equipos', 'Flota y estado operativo'],
          ['tareas', 'Tareas y responsables'],
        ]),
      };
    }
    if (herramienta === 'proponer_reposicion') {
      const propuesta = crearPropuesta(
        'Reposición de stock crítico',
        'Borrador de reposición para productos con stock por debajo del mínimo. Requiere aprobación humana.',
        [
          { descripcion: 'Filtro hidráulico 120', cantidad: 20, motivo: 'Stock 4 / mínimo 12' },
          { descripcion: 'Rodamiento SKF 6208', cantidad: 18, motivo: 'Stock 2 / mínimo 10' },
          { descripcion: 'Aceite 15W-40 (balde)', cantidad: 30, motivo: 'Stock 6 / mínimo 20' },
          { descripcion: 'Electrodo E6013 (kg)', cantidad: 60, motivo: 'Stock 18 / mínimo 50' },
        ],
      );
      return {
        herramienta,
        texto: 'Preparé una propuesta de «Reposición de stock crítico» con 4 productos. Queda pendiente de tu aprobación en la tarjeta.',
        propuesta,
      };
    }
    if (herramienta === 'proponer_requerimiento') {
      const propuesta = crearPropuesta(
        'Requerimiento de compra',
        'Borrador de compra de repuestos y suministros para el área de Logística.',
        [
          { descripcion: 'Compra de repuestos y suministros', cantidad: 1, motivo: 'Área: Logística · monto estimado 2,500 USD' },
        ],
      );
      return {
        herramienta,
        texto: 'Preparé una propuesta de «Requerimiento de compra» con 1 ítem. Queda pendiente de tu aprobación en la tarjeta.',
        propuesta,
      };
    }
    return { texto: 'No pude resolver esa consulta en la demo.' };
  }

  function respuestaSse(mensaje, rol) {
    const encoder = new TextEncoder();
    const resultado = redactar(mensaje, rol);
    const conversacionId = `demo-${++secuenciaConversacion}`;
    const eventos = [['inicio', { conversacionId }]];
    if (resultado.herramienta) {
      eventos.push(['herramienta', { nombre: resultado.herramienta, estado: 'ejecutando' }]);
      eventos.push(['herramienta', { nombre: resultado.herramienta, estado: 'ok' }]);
    }
    if (resultado.texto) {
      const palabras = resultado.texto.split(/(?<=\s)/);
      const mitad = Math.max(1, Math.floor(palabras.length / 2));
      eventos.push(['texto', { delta: palabras.slice(0, mitad).join('') }]);
      eventos.push(['texto', { delta: palabras.slice(mitad).join('') }]);
    }
    if (resultado.tabla) eventos.push(['tabla', resultado.tabla]);
    if (resultado.propuesta) eventos.push(['propuesta', resultado.propuesta]);
    eventos.push(['fin', { conversacionId, texto: resultado.texto || '' }]);

    const stream = new ReadableStream({
      async start(controller) {
        for (const [tipo, datos] of eventos) {
          if (tipo === 'herramienta' || tipo === 'texto') {
            await new Promise((resolve) => setTimeout(resolve, 280));
          }
          controller.enqueue(encoder.encode(`event: ${tipo}\ndata: ${JSON.stringify(datos)}\n\n`));
        }
        controller.close();
      },
    });
    return new Response(stream, {
      status: 200,
      headers: { 'Content-Type': 'text/event-stream; charset=utf-8', 'Cache-Control': 'no-cache' },
    });
  }

  const fetchOriginal = window.fetch.bind(window);
  window.fetch = async function (input, init) {
    const url = obtenerRuta(input);
    if (!url.pathname.startsWith('/api/')) return fetchOriginal(input, init);
    const metodo = String((init && init.method) || (input && input.method) || 'GET').toUpperCase();
    const ruta = url.pathname;

    if (ruta === '/api/salud' && metodo === 'GET') {
      return json({ ok: true, nombre: 'Vulpex Asistente ERP', version: '1.0.0', modo: 'demo' });
    }
    if (ruta === '/api/info' && metodo === 'GET') {
      return json(infoAsistente(url.searchParams.get('rol')));
    }
    if (ruta === '/api/propuestas' && metodo === 'GET') {
      return json({ propuestas: propuestas.map((p) => ({ ...p, items: p.items.map((i) => ({ ...i })) })) });
    }
    const decidir = ruta.match(/^\/api\/propuestas\/([^/]+)\/decidir$/);
    if (decidir && metodo === 'POST') {
      const propuesta = propuestas.find((p) => p.id === decodeURIComponent(decidir[1]));
      if (!propuesta) return json({ error: 'propuesta-no-encontrada' }, 404);
      const cuerpo = await leerCuerpo(input, init);
      if (cuerpo.decision !== 'aprobar' && cuerpo.decision !== 'rechazar') return json({ error: 'decision-invalida' }, 400);
      if (propuesta.estado !== 'pendiente') return json({ error: 'propuesta-ya-decidida', propuesta }, 409);
      propuesta.estado = cuerpo.decision === 'aprobar' ? 'aprobada' : 'rechazada';
      return json({ ok: true, propuesta });
    }
    if (ruta === '/api/chat' && metodo === 'POST') {
      const cuerpo = await leerCuerpo(input, init);
      const mensaje = String(cuerpo.mensaje || '').trim();
      if (!mensaje || mensaje.length > 2000) return json({ error: 'mensaje-requerido' }, 400);
      return respuestaSse(mensaje, cuerpo.rol);
    }
    return json({ error: 'no-encontrado' }, 404);
  };
})();
