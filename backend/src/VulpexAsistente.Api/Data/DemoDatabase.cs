using System.Globalization;
using Microsoft.Data.Sqlite;

namespace VulpexAsistente.Api.Data;

/// <summary>
/// Base SQLite de demostración con datos ficticios. Las herramientas abren conexiones
/// en modo solo lectura; esta clase solo usa una conexión de escritura para crear y sembrar.
/// </summary>
public sealed class DemoDatabase
{
    private readonly string _ruta;
    private readonly object _candado = new();
    private bool _inicializada;

    public DemoDatabase(string ruta)
    {
        _ruta = Path.GetFullPath(ruta);
        Inicializar();
    }

    public string Ruta => _ruta;

    public void Inicializar()
    {
        lock (_candado)
        {
            if (_inicializada && File.Exists(_ruta)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(_ruta)!);
            using var conexion = new SqliteConnection($"Data Source={_ruta};Mode=ReadWriteCreate;Cache=Shared");
            conexion.Open();
            using (var comando = conexion.CreateCommand())
            {
                comando.CommandText = Esquema;
                comando.ExecuteNonQuery();
            }

            using var conteo = conexion.CreateCommand();
            conteo.CommandText = "SELECT COUNT(*) FROM ventas";
            var existe = Convert.ToInt64(conteo.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            if (!existe) Sembrar(conexion);
            _inicializada = true;
        }
    }

    public async Task<SqliteConnection> AbrirLecturaAsync(CancellationToken ct)
    {
        var conexion = new SqliteConnection($"Data Source={_ruta};Mode=ReadOnly;Cache=Shared");
        await conexion.OpenAsync(ct);
        return conexion;
    }

    private static void Sembrar(SqliteConnection conexion)
    {
        using var transaccion = conexion.BeginTransaction();
        using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = DatosSemilla;
        comando.ExecuteNonQuery();
        transaccion.Commit();
    }

    private const string Esquema = """
        CREATE TABLE IF NOT EXISTS ventas (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            periodo TEXT NOT NULL,
            linea TEXT NOT NULL,
            zona TEXT NOT NULL,
            moneda TEXT NOT NULL,
            ingreso REAL NOT NULL
        );
        CREATE TABLE IF NOT EXISTS inventario (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            producto TEXT NOT NULL,
            almacen TEXT NOT NULL,
            stock INTEGER NOT NULL,
            minimo INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS equipos (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            equipo TEXT NOT NULL,
            estado TEXT NOT NULL,
            dias_en_taller INTEGER NOT NULL,
            responsable TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS ordenes_compra (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            numero TEXT NOT NULL,
            proveedor TEXT NOT NULL,
            estado TEXT NOT NULL,
            monto REAL NOT NULL,
            fecha_vencimiento TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS cuentas_cobrar (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            cliente TEXT NOT NULL,
            documento TEXT NOT NULL,
            fecha TEXT NOT NULL,
            total REAL NOT NULL,
            pagado REAL NOT NULL,
            saldo REAL NOT NULL,
            estado TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS requerimientos (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            numero TEXT NOT NULL,
            descripcion TEXT NOT NULL,
            area TEXT NOT NULL,
            monto REAL NOT NULL,
            estado TEXT NOT NULL,
            solicitante TEXT NOT NULL,
            fecha TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS tareas (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            titulo TEXT NOT NULL,
            responsable TEXT NOT NULL,
            prioridad TEXT NOT NULL,
            estado TEXT NOT NULL,
            fecha_limite TEXT NOT NULL
        );
        """;

    private static readonly string DatosSemilla = $"""
        INSERT INTO ventas (periodo, linea, zona, moneda, ingreso) VALUES
            ('Noviembre 2026', 'Línea A', 'Norte', 'USD', 74200),
            ('Noviembre 2026', 'Línea B', 'Centro', 'USD', 58650),
            ('Noviembre 2026', 'Línea C', 'Sur', 'USD', 51400);
        INSERT INTO inventario (producto, almacen, stock, minimo) VALUES
            ('Cable de acero 1/2"', 'Almacén Central', 8, 25),
            ('Filtro hidráulico HF-7', 'Taller', 3, 12),
            ('Rodamiento 6205', 'Almacén Sur', 5, 20),
            ('Aceite ISO 46 (baldes)', 'Almacén Central', 4, 10);
        INSERT INTO equipos (equipo, estado, dias_en_taller, responsable) VALUES
            ('Camión 01', 'En taller', 3, 'M. Torres'),
            ('Cargador 02', 'Operativo', 0, 'L. Díaz'),
            ('Excavadora 03', 'En taller', 7, 'R. Salas'),
            ('Camioneta 04', 'Operativo', 0, 'P. Gómez');
        INSERT INTO ordenes_compra (numero, proveedor, estado, monto, fecha_vencimiento) VALUES
            ('OC-2045', 'Proveedor Norte', 'pendiente', 12400, '{Fecha(2)}'),
            ('OC-2047', 'Proveedor Sur', 'pendiente', 8300, '{Fecha(5)}'),
            ('OC-2051', 'Proveedor Centro', 'pendiente', 5600, '{Fecha(12)}');
        INSERT INTO cuentas_cobrar (cliente, documento, fecha, total, pagado, saldo, estado) VALUES
            ('Minera Andina S.A.', 'F001-0001286', '{Fecha(-12)}', 1286.2, 500, 786.2, 'emitido'),
            ('Constructora Litoral S.A.C.', 'F001-0001291', '{Fecha(-8)}', 2490, 0, 2490, 'emitido'),
            ('Agroindustrial Sur E.I.R.L.', 'B001-0000421', '{Fecha(-5)}', 666.7, 666.7, 0, 'emitido'),
            ('Servicios Industriales Delta S.A.', 'F001-0001302', '{Fecha(-3)}', 4100, 1200, 2900, 'emitido');
        INSERT INTO requerimientos (numero, descripcion, area, monto, estado, solicitante, fecha) VALUES
            ('REQ-0001', 'Repuestos críticos para bomba de agua', 'Mantenimiento', 1850, 'aprobado', 'Rosa Huamán', '{Fecha(-20)}'),
            ('REQ-0002', 'Equipo de protección personal nueva cuadrilla', 'Seguridad', 2450, 'pendiente', 'Lucía Torres', '{Fecha(-6)}'),
            ('REQ-0003', 'Reactivos de laboratorio para campaña de muestras', 'Laboratorio', 4100, 'pendiente', 'Carla Núñez', '{Fecha(-4)}'),
            ('REQ-0004', 'Renovación de licencias de software de diseño', 'TI', 9800, 'rechazado', 'Sofía Herrera', '{Fecha(-15)}');
        INSERT INTO tareas (titulo, responsable, prioridad, estado, fecha_limite) VALUES
            ('Revisar stock crítico de repuestos', 'Rosa Huamán', 'alta', 'pendiente', '{Fecha(2)}'),
            ('Cerrar mantenimiento de Excavadora 03', 'Mario Torres', 'alta', 'en_progreso', '{Fecha(1)}'),
            ('Preparar reporte mensual de producción', 'Pedro Gómez', 'media', 'completada', '{Fecha(-1)}');
        """;

    private static string Fecha(int dias) =>
        DateTime.UtcNow.Date.AddDays(dias).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
