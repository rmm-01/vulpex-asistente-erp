# Vulpex Asistente ERP · backend .NET + frontend Angular

Asistente de gestión para un ERP de demostración: recibe preguntas en lenguaje natural, decide qué herramienta consultar, ejecuta consultas **SQL de solo lectura** sobre una base SQLite con datos ficticios, transmite la respuesta por **SSE** y deja las escrituras como **propuestas pendientes de aprobación** en una bandeja.

Proyecto de portafolio, creado desde cero con una marca genérica y sin datos ni servicios externos obligatorios.

[![CI](https://github.com/rmm-01/vulpex-asistente-erp/actions/workflows/ci.yml/badge.svg)](https://github.com/rmm-01/vulpex-asistente-erp/actions/workflows/ci.yml)
[![Demo web](https://img.shields.io/badge/demo%20web-GitHub%20Pages-2F80ED?style=flat-square&logo=githubpages&logoColor=white)](https://rmm-01.github.io/vulpex-asistente-erp/)

## Probar ahora

- **Demo web en línea**: [rmm-01.github.io/vulpex-asistente-erp](https://rmm-01.github.io/vulpex-asistente-erp/). Corre 100 % en el navegador con backend simulado y datos ficticios; las propuestas viven en memoria.
- **Requisitos locales**: .NET SDK 10 y Node.js 20+.
- **Dos terminales**: backend `cd backend && dotnet run --project src/VulpexAsistente.Api --urls http://127.0.0.1:5080`; frontend `cd frontend && npm install && npm start` y abre `http://localhost:4200`.
- **Una sola URL**: compila `cd frontend && npm run build`, luego `cd ../backend && dotnet run --project src/VulpexAsistente.Api --urls http://127.0.0.1:5080` y abre `http://127.0.0.1:5080`.
- Corre en modo **demo** local con datos ficticios y roles de demostración, sin API keys. El historial y las propuestas viven en memoria: **Nueva conversación** inicia un chat nuevo y reiniciar el backend limpia todo.

![Recorrido por el asistente ERP: ventas, propuesta de reposición, bandeja y aprobación](docs/demo.gif)

![Chat del asistente ERP con ventas del mes y tabla](docs/captura-chat.png)

![Arquitectura](docs/arquitectura.svg)

## Qué incluye

- **Backend .NET 10 minimal API**:
  - Bucle de *tool-calling* en `AssistantOrchestrator` con historial por conversación y tope de pasos.
  - 11 herramientas: ventas por periodo, cuentas por cobrar, stock crítico, equipos en taller, órdenes y compras pendientes, requerimientos pendientes, describir tablas, `consultar_sql`, `proponer_reposicion` y `proponer_requerimiento`.
  - Roles de demostración (Administrador, Gerencia, Ventas, Almacén, Logística) que filtran las herramientas disponibles y bloquean propuestas no permitidas.
  - **Doble barrera para SQL libre**: validador `SqlReadOnlyGuard` (solo `SELECT`/`WITH`, una sentencia, sin comentarios ni comandos peligrosos) + conexión SQLite abierta en modo `ReadOnly`, timeout de 3 segundos y límite de filas.
  - **Propuestas con aprobación**: las herramientas no escriben datos; crean borradores que se aprueban o rechazan por API.
  - **Proveedor demo determinista** (`DemoChatModel`) para correr sin API keys, y **adaptador real de Anthropic** (`AnthropicChatModel`) usando la API de Messages y tool use.
  - **Streaming SSE** con eventos `inicio`, `herramienta`, `texto`, `tabla`, `propuesta`, `fin` y `error`.
  - **CORS acotado** a los orígenes de desarrollo configurados.
- **Frontend Angular 22**:
  - Chat con streaming, indicador de herramienta, tablas dinámicas con copiar/CSV y tarjetas de propuesta.
  - Selector de rol de demostración, dictado por voz y lectura en voz alta opcional de respuestas.
  - Bandeja lateral con todas las propuestas y acciones Aprobar / Rechazar.
  - UI responsive con Angular signals y control flow moderno (`@if`, `@for`), sin librerías extra.
- **38 pruebas automáticas** en xUnit: validador SQL, herramientas, orquestador, conversación, roles, propuestas, API SSE con `WebApplicationFactory` y adaptador de Anthropic con HTTP simulado.

## Cómo correrlo

Requisitos: .NET SDK 10, Node.js 20+ (probado con Node 24).

### 1. Backend

```bash
cd backend
dotnet run --project src/VulpexAsistente.Api --urls http://127.0.0.1:5080
```

La base SQLite de demostración se crea y siembra automáticamente en `backend/src/VulpexAsistente.Api/data/vulpex-demo.db`.

### 2. Frontend (desarrollo)

En otra terminal:

```bash
cd frontend
npm install
npm start
```

Abre `http://localhost:4200`. El proxy de Angular reenvía `/api` al backend en `127.0.0.1:5080`.

### Opción de una sola URL

El build de Angular se puede emitir dentro del backend y servirlo desde la misma API:

```bash
cd frontend
npm run build
cd ../backend
dotnet run --project src/VulpexAsistente.Api --urls http://127.0.0.1:5080
```

Luego abre `http://127.0.0.1:5080`.

### Pruebas

```bash
cd backend
dotnet test VulpexAsistente.slnx
```

## Preguntas de ejemplo

- «¿Cuánto vendimos este mes?»
- «¿Qué productos tienen stock crítico?»
- «¿Qué equipos están en taller?»
- «¿Qué órdenes de compra vencen pronto?»
- «Genera una propuesta para reponer stock»
- «Describe las tablas disponibles» (el adaptador real puede usar `describir_tablas` y `consultar_sql`; el modelo demo enruta las consultas fijas)

## Usar el proveedor real de Anthropic (opcional)

Por defecto `Asistente:Proveedor` es `demo`, por lo que no se hace ninguna llamada externa. Para probar el adaptador real, configura la clave y el modelo (nunca subas la clave al repo):

```bash
# PowerShell
$env:ANTHROPIC_API_KEY = "tu-clave"
$env:Asistente__Proveedor = "anthropic"
$env:Asistente__Modelo = "claude-sonnet-4-5"
dotnet run --project backend/src/VulpexAsistente.Api --urls http://127.0.0.1:5080
```

Si `Proveedor=anthropic` pero no hay clave, la app registra un aviso y usa el motor demo local. El prompt del sistema pide consultar con herramientas antes de responder y no ejecutar escrituras; las propuestas siguen requiriendo aprobación.

## API

| Método | Ruta | Descripción |
|---|---|---|
| GET | `/api/salud` | Estado y modo (`demo` / `anthropic`). |
| GET | `/api/info` | Nombre, modelo, sugerencias y herramientas registradas. |
| POST | `/api/chat` | `{ mensaje, conversacionId? }` → `text/event-stream` (SSE). |
| GET | `/api/propuestas` | Lista la bandeja de propuestas. |
| POST | `/api/propuestas/{id}/decidir` | `{ decision: "aprobar" \| "rechazar" }`. |

## Estructura

```
backend/
  VulpexAsistente.slnx
  src/VulpexAsistente.Api/
    Program.cs                 DI, CORS, estáticos y arranque
    Data/DemoDatabase.cs       Esquema y datos ficticios SQLite
    Engine/
      AssistantOrchestrator.cs Bucle de herramientas, eventos SSE e historial
      DemoChatModel.cs         Modelo determinista local
      AnthropicChatModel.cs    Adaptador real Anthropic Messages + tool use
      SqlReadOnlyGuard.cs      Validador de SQL de solo lectura
      SqlReadOnlyExecutor.cs   Ejecución limitada sobre conexión ReadOnly
      ProposalStore.cs         Bandeja de propuestas en memoria
      ConversationStore.cs     Historial acotado por conversación
      Tooling.cs               Contratos de herramientas y registro
      Tools/                   Herramientas fijas y de SQL
    Endpoints/ApiEndpoints.cs  Rutas HTTP y streaming SSE
    Models/ChatModels.cs       DTOs y modelos internos
  tests/VulpexAsistente.Tests/   Pruebas xUnit (38)
frontend/
  src/app/
    app.ts / app.html / app.css  UI Angular con signals
    asistente.service.ts         Cliente fetch + parser SSE
    models.ts                    Tipos del contrato
  proxy.conf.json                Proxy /api → backend en desarrollo
docs/                            Captura y diagrama
```

## Decisiones de seguridad y alcance

- **SQL libre acotado**: el guard bloquea DML/DDL, `PRAGMA`, `ATTACH`, comentarios, múltiples sentencias y tablas internas de SQLite; además la conexión es `Mode=ReadOnly`, con timeout y máximo de filas. En producción convendría sumar allowlist de tablas/columnas por rol y autorización real.
- **Sin secretos en el repo**: la clave de Anthropic se lee de entorno/configuración local; los datos son ficticios.
- **Sin autenticación en la demo**: pensado para correr local; un despliegue real necesita login, cuotas y auditoría.
- **Propuestas en memoria**: se pierden al reiniciar el backend; no ejecutan acciones reales.
- **No incluye**: RAG sobre documentos, adjuntos, memoria entre sesiones ni persistencia del historial en base de datos. El foco es el bucle de herramientas, los roles, el guard SQL, el streaming, la voz y la aprobación de escrituras.

## Licencia

MIT. Ver [LICENSE](LICENSE).
