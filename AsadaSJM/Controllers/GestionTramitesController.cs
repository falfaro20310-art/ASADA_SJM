using AsadaSJM.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace AsadaSJM.Controllers;

[Authorize(Roles = "Administrador")]
public sealed class GestionTramitesController : Controller
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<GestionTramitesController> _logger;

    public GestionTramitesController(IConfiguration configuration, ILogger<GestionTramitesController> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    // Consulta general: no depende del modelo antiguo de Entity Framework.
    // La tabla de disponibilidad es opcional para admitir otros tipos de trámite.
    private const string ConsultaBase = @"
        SELECT t.IdTramite,
               COALESCE(NULLIF(s.NumeroTramite, ''), CONCAT('T-', t.IdTramite)) AS NumeroTramite,
               tt.Nombre AS TipoTramite,
               COALESCE(NULLIF(s.NombreSolicitante, ''), LTRIM(RTRIM(CONCAT(u.Nombres, ' ', u.PrimerApellido, ' ', u.SegundoApellido)))) AS Solicitante,
               COALESCE(u.Identificacion, '') AS Identificacion,
               COALESCE(a.NumeroPaja, '') AS NumeroPaja,
               COALESCE(a.NIS, '') AS NIS,
               t.FechaSolicitud, t.FechaFinalizacion, t.Estado,
               COALESCE(t.Observaciones, '') AS Observaciones,
               CAST(CASE WHEN s.IdTramite IS NOT NULL AND tt.Nombre COLLATE Latin1_General_CI_AI = 'Disponibilidad Hidrica' THEN 1 ELSE 0 END AS bit) AS EsDisponibilidad,
               CAST(CASE WHEN EXISTS (
                   SELECT 1 FROM dbo.EVALUACION_DISPONIBILIDAD_HIDRICA e
                   WHERE e.IdTramite = t.IdTramite
                     AND e.EstadoEvaluacion = 'Aprobado'
                     AND NULLIF(e.RutaConstancia, '') IS NOT NULL
               ) THEN 1 ELSE 0 END AS bit) AS TieneConstancia
        FROM dbo.TRAMITE t
        INNER JOIN dbo.TIPO_TRAMITE tt ON tt.IdTipoTramite = t.IdTipoTramite
        LEFT JOIN dbo.USUARIO u ON u.IdUsuario = t.IdUsuario
        LEFT JOIN dbo.ABONADO a ON a.IdAbonado = t.IdAbonado
        OUTER APPLY (
            SELECT TOP (1) sd.IdTramite, sd.NumeroTramite, sd.NombreSolicitante
            FROM dbo.SOLICITUD_DISPONIBILIDAD_HIDRICA sd
            WHERE sd.IdTramite = t.IdTramite
            ORDER BY sd.NumeroTramite
        ) s ";

    [HttpGet]
    public async Task<IActionResult> Index(string? busqueda, string? filtro)
    {
        var modelo = new GestionTramitesViewModel
        {
            Busqueda = (busqueda ?? string.Empty).Trim(),
            Filtro = filtro is "Pendientes" or "Finalizados" or "Aprobados" or "Rechazados" ? filtro : "Todos"
        };
        if (modelo.Busqueda.Length > 200) modelo.Busqueda = modelo.Busqueda[..200];
        try
        {
            await using var conexion = NuevaConexion();
            await conexion.OpenAsync();
            const string condiciones = @"
                WHERE (@Busqueda = '' OR
                    CHARINDEX(@Busqueda, COALESCE(s.NumeroTramite, CONCAT('T-', t.IdTramite))) > 0 OR
                    CHARINDEX(@Busqueda, CONVERT(nvarchar(20), t.IdTramite)) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(s.NombreSolicitante, '')) > 0 OR
                    CHARINDEX(@Busqueda, CONCAT(u.Nombres, ' ', u.PrimerApellido, ' ', u.SegundoApellido)) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(u.Identificacion, '')) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(a.NumeroPaja, '')) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(a.NIS, '')) > 0 OR
                    CHARINDEX(@Busqueda, tt.Nombre) > 0)
                ORDER BY t.FechaSolicitud DESC, t.IdTramite DESC;";
            await using var comando = new SqlCommand(ConsultaBase + condiciones, conexion);
            comando.Parameters.Add("@Busqueda", SqlDbType.NVarChar, 200).Value = modelo.Busqueda;
            var registros = new List<GestionTramiteFilaViewModel>();
            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync()) registros.Add(LeerTramite(lector));
            modelo.Total = registros.Count;
            modelo.Pendientes = registros.Count(t => !t.EsFinalizado);
            modelo.Finalizados = registros.Count(t => t.EsFinalizado);
            modelo.Tramites = modelo.Filtro switch
            {
                "Pendientes" => registros.Where(t => !t.EsFinalizado).ToList(),
                "Finalizados" => registros.Where(t => t.EsFinalizado).ToList(),
                "Aprobados" => registros.Where(t => t.Estado.Equals("Aprobado", StringComparison.OrdinalIgnoreCase)).ToList(),
                "Rechazados" => registros.Where(t => t.Estado.Equals("Rechazado", StringComparison.OrdinalIgnoreCase)).ToList(),
                _ => registros
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar el panel administrativo de trámites.");
            ModelState.AddModelError(string.Empty, "No fue posible consultar los trámites. Revise la conexión y la estructura de la base de datos.");
        }
        return View(modelo);
    }

    [HttpGet]
    public async Task<IActionResult> Detalle(int id)
    {
        if (id <= 0) return NotFound();
        var modelo = new GestionTramiteDetalleViewModel();
        try
        {
            await using var conexion = NuevaConexion();
            await conexion.OpenAsync();
            await using (var comando = new SqlCommand(ConsultaBase + " WHERE t.IdTramite = @IdTramite;", conexion))
            {
                comando.Parameters.Add("@IdTramite", SqlDbType.Int).Value = id;
                await using var lector = await comando.ExecuteReaderAsync();
                if (!await lector.ReadAsync()) return NotFound();
                modelo.Tramite = LeerTramite(lector);
            }
            const string consulta = @"
                SELECT ts.Fecha, ts.Comentario, ts.EstadoAnterior, ts.EstadoNuevo,
                       LTRIM(RTRIM(CONCAT(u.Nombres, ' ', u.PrimerApellido, ' ', u.SegundoApellido))) AS Responsable
                FROM dbo.TRAMITE_SEGUIMIENTO ts
                LEFT JOIN dbo.USUARIO u ON u.IdUsuario = ts.IdUsuario
                WHERE ts.IdTramite = @IdTramite
                ORDER BY ts.Fecha DESC, ts.IdSeguimiento DESC;";
            await using var movimientos = new SqlCommand(consulta, conexion);
            movimientos.Parameters.Add("@IdTramite", SqlDbType.Int).Value = id;
            await using var historial = await movimientos.ExecuteReaderAsync();
            while (await historial.ReadAsync())
            {
                modelo.Seguimiento.Add(new GestionTramiteMovimientoViewModel
                {
                    Fecha = Convert.ToDateTime(historial["Fecha"]),
                    Responsable = Texto(historial, "Responsable"),
                    Comentario = Texto(historial, "Comentario"),
                    EstadoAnterior = Texto(historial, "EstadoAnterior"),
                    EstadoNuevo = Texto(historial, "EstadoNuevo")
                });
            }
            return View(modelo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar el seguimiento del trámite {IdTramite}.", id);
            TempData["ErrorGestionTramites"] = "No fue posible consultar el expediente. Revise la conexión a la base de datos.";
            return RedirectToAction(nameof(Index));
        }
    }

    private SqlConnection NuevaConexion() => new(_configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("No se configuró DefaultConnection."));

    private static string Texto(SqlDataReader lector, string campo) => lector[campo] == DBNull.Value ? string.Empty : lector[campo]?.ToString() ?? string.Empty;

    private static GestionTramiteFilaViewModel LeerTramite(SqlDataReader lector) => new()
    {
        IdTramite = Convert.ToInt32(lector["IdTramite"]),
        NumeroTramite = Texto(lector, "NumeroTramite"),
        TipoTramite = Texto(lector, "TipoTramite"),
        Solicitante = Texto(lector, "Solicitante"),
        Identificacion = Texto(lector, "Identificacion"),
        NumeroPaja = Texto(lector, "NumeroPaja"),
        NIS = Texto(lector, "NIS"),
        FechaSolicitud = Convert.ToDateTime(lector["FechaSolicitud"]),
        FechaFinalizacion = lector["FechaFinalizacion"] == DBNull.Value ? null : Convert.ToDateTime(lector["FechaFinalizacion"]),
        Estado = Texto(lector, "Estado"),
        Observaciones = Texto(lector, "Observaciones"),
        EsDisponibilidad = Convert.ToBoolean(lector["EsDisponibilidad"]),
        TieneConstancia = Convert.ToBoolean(lector["TieneConstancia"])
    };
}
