using AsadaSJM.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Globalization;

namespace AsadaSJM.Controllers;

[Authorize(Roles = "Administrador,Operativo")]
public sealed class DocumentosController : Controller
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<DocumentosController> _logger;

    public DocumentosController(IConfiguration configuration, IWebHostEnvironment environment,
        ILogger<DocumentosController> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? busqueda, string? tipo, string? filtro)
    {
        var modelo = new GestionDocumentosViewModel
        {
            Busqueda = (busqueda ?? string.Empty).Trim(),
            Tipo = (tipo ?? string.Empty).Trim(),
            Filtro = filtro is "Vigentes" or "PorVencer" or "Vencidos" or "SinVigencia" ? filtro : "Todos"
        };
        if (modelo.Busqueda.Length > 200) modelo.Busqueda = modelo.Busqueda[..200];
        if (modelo.Tipo.Length > 100) modelo.Tipo = modelo.Tipo[..100];
        try
        {
            await using var conexion = NuevaConexion();
            await conexion.OpenAsync();
            const string sql = @"
                SELECT d.IdDocumento, d.IdTramite, d.NombreArchivo, d.FechaCarga,
                       COALESCE(NULLIF(LTRIM(RTRIM(d.TipoDocumento)), ''), 'Sin clasificar') AS TipoDocumento,
                       d.FechaEmision, d.VigenciaDias,
                       COALESCE(NULLIF(s.NumeroTramite, ''), CONCAT('T-', t.IdTramite)) AS NumeroTramite,
                       tt.Nombre AS TipoTramite,
                       COALESCE(NULLIF(s.NombreSolicitante, ''), LTRIM(RTRIM(CONCAT(u.Nombres, ' ', u.PrimerApellido, ' ', u.SegundoApellido)))) AS Solicitante,
                       u.Identificacion
                FROM dbo.TRAMITE_DOCUMENTO d
                INNER JOIN dbo.TRAMITE t ON t.IdTramite = d.IdTramite
                INNER JOIN dbo.TIPO_TRAMITE tt ON tt.IdTipoTramite = t.IdTipoTramite
                INNER JOIN dbo.USUARIO u ON u.IdUsuario = t.IdUsuario
                LEFT JOIN dbo.SOLICITUD_DISPONIBILIDAD_HIDRICA s ON s.IdTramite = t.IdTramite
                WHERE (@Busqueda = '' OR
                    CHARINDEX(@Busqueda, d.NombreArchivo) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(d.TipoDocumento, '')) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(NULLIF(s.NumeroTramite, ''), CONCAT('T-', t.IdTramite))) > 0 OR
                    CHARINDEX(@Busqueda, COALESCE(s.NombreSolicitante, '')) > 0 OR
                    CHARINDEX(@Busqueda, CONCAT(u.Nombres, ' ', u.PrimerApellido, ' ', u.SegundoApellido)) > 0 OR
                    CHARINDEX(@Busqueda, u.Identificacion) > 0 OR
                    CHARINDEX(@Busqueda, tt.Nombre) > 0)
                ORDER BY d.FechaCarga DESC, d.IdDocumento DESC;";
            var registros = new List<GestionDocumentoFilaViewModel>();
            await using (var comando = new SqlCommand(sql, conexion))
            {
                comando.Parameters.Add("@Busqueda", SqlDbType.NVarChar, 200).Value = modelo.Busqueda;
                await using var lector = await comando.ExecuteReaderAsync();
                while (await lector.ReadAsync())
                {
                    registros.Add(new GestionDocumentoFilaViewModel
                    {
                        IdDocumento = Convert.ToInt32(lector["IdDocumento"]),
                        IdTramite = Convert.ToInt32(lector["IdTramite"]),
                        NumeroTramite = Texto(lector, "NumeroTramite"),
                        TipoTramite = Texto(lector, "TipoTramite"),
                        Solicitante = Texto(lector, "Solicitante"),
                        Identificacion = Texto(lector, "Identificacion"),
                        NombreArchivo = Texto(lector, "NombreArchivo"),
                        TipoDocumento = Texto(lector, "TipoDocumento"),
                        FechaCarga = Convert.ToDateTime(lector["FechaCarga"]),
                        FechaEmision = lector["FechaEmision"] == DBNull.Value ? null : Convert.ToDateTime(lector["FechaEmision"]),
                        VigenciaDias = lector["VigenciaDias"] == DBNull.Value ? null : Convert.ToInt32(lector["VigenciaDias"])
                    });
                }
            }
            // Mantiene disponibles todos los tipos aunque la búsqueda no devuelva resultados.
            const string sqlTipos = @"SELECT DISTINCT COALESCE(NULLIF(LTRIM(RTRIM(TipoDocumento)), ''), 'Sin clasificar') AS Tipo
                FROM dbo.TRAMITE_DOCUMENTO ORDER BY Tipo;";
            await using (var comando = new SqlCommand(sqlTipos, conexion))
            await using (var lector = await comando.ExecuteReaderAsync())
                while (await lector.ReadAsync()) modelo.Tipos.Add(Texto(lector, "Tipo"));
            if (modelo.Tipo.Length > 0 && !modelo.Tipos.Contains(modelo.Tipo, StringComparer.OrdinalIgnoreCase))
                modelo.Tipos.Add(modelo.Tipo);
            if (modelo.Tipo.Length > 0)
                registros = registros.Where(d => d.TipoDocumento.Equals(modelo.Tipo, StringComparison.OrdinalIgnoreCase)).ToList();
            var hoy = DateTime.Today;
            modelo.Total = registros.Count;
            modelo.Vigentes = registros.Count(d => d.EstadoVigencia(hoy) == "Vigentes");
            modelo.PorVencer = registros.Count(d => d.EstadoVigencia(hoy) == "PorVencer");
            modelo.Vencidos = registros.Count(d => d.EstadoVigencia(hoy) == "Vencidos");
            modelo.SinVigencia = registros.Count(d => d.EstadoVigencia(hoy) == "SinVigencia");
            modelo.Documentos = modelo.Filtro == "Todos" ? registros : registros.Where(d => d.EstadoVigencia(hoy) == modelo.Filtro).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar los documentos de trámites.");
            ModelState.AddModelError(string.Empty, "No fue posible consultar los documentos. Revise la conexión a la base de datos.");
        }
        return View(modelo);
    }

    [HttpGet]
    public async Task<IActionResult> Descargar(int id)
    {
        if (id <= 0) return NotFound();
        try
        {
            int idTramite;
            string rutaRegistrada, nombre;
            await using (var conexion = NuevaConexion())
            {
                await conexion.OpenAsync();
                const string sql = "SELECT IdTramite, RutaArchivo, NombreArchivo FROM dbo.TRAMITE_DOCUMENTO WHERE IdDocumento = @IdDocumento;";
                await using var comando = new SqlCommand(sql, conexion);
                comando.Parameters.Add("@IdDocumento", SqlDbType.Int).Value = id;
                await using var lector = await comando.ExecuteReaderAsync();
                if (!await lector.ReadAsync()) return NotFound();
                idTramite = Convert.ToInt32(lector["IdTramite"]);
                rutaRegistrada = Texto(lector, "RutaArchivo");
                nombre = Texto(lector, "NombreArchivo");
            }
            string? ruta = ResolverRuta(rutaRegistrada, idTramite);
            if (ruta is null)
            {
                TempData["ErrorDocumentos"] = "El archivo no está disponible en este servidor o su ruta no es válida.";
                return RedirectToAction(nameof(Index));
            }
            // Se usa el nombre registrado exclusivamente para la descarga, nunca para localizar archivos.
            nombre = Path.GetFileName(nombre.Replace('\\', '/')).Replace("\r", "").Replace("\n", "");
            if (string.IsNullOrWhiteSpace(nombre)) nombre = Path.GetFileName(ruta);
            if (!Path.HasExtension(nombre)) nombre += Path.GetExtension(ruta);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "no-store";
            return PhysicalFile(ruta, "application/octet-stream", nombre);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al descargar el documento {IdDocumento}.", id);
            TempData["ErrorDocumentos"] = "No fue posible descargar el archivo.";
            return RedirectToAction(nameof(Index));
        }
    }

    private string? ResolverRuta(string rutaRegistrada, int idTramite)
    {
        if (string.IsNullOrWhiteSpace(rutaRegistrada)) return null;
        // Únicamente se admiten las dos estructuras históricas del proyecto.
        string normalizada = rutaRegistrada.Replace('\\', '/');
        if (normalizada.StartsWith("/")) normalizada = normalizada[1..];
        string[] partes = normalizada.Split('/');
        if (partes.Length != 4 || !int.TryParse(partes[2], NumberStyles.None, CultureInfo.InvariantCulture, out int carpetaId)
            || carpetaId != idTramite || partes[2] != idTramite.ToString(CultureInfo.InvariantCulture)) return null;
        string archivo = partes[3];
        if (string.IsNullOrWhiteSpace(archivo) || archivo is "." or ".." || archivo.EndsWith('.') || archivo.EndsWith(' ')
            || archivo.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || archivo.Contains(':')) return null;
        string baseRaiz;
        string primerDirectorio;
        if (partes[0].Equals("App_Data", StringComparison.OrdinalIgnoreCase) && partes[1].Equals("tramites", StringComparison.OrdinalIgnoreCase))
        {
            baseRaiz = _environment.ContentRootPath;
            primerDirectorio = "App_Data";
        }
        else if (partes[0].Equals("documentos", StringComparison.OrdinalIgnoreCase) && partes[1].Equals("tramites", StringComparison.OrdinalIgnoreCase))
        {
            baseRaiz = _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");
            primerDirectorio = "documentos";
        }
        else return null;
        string primerNivel = Path.Combine(baseRaiz, primerDirectorio);
        string segundoNivel = Path.Combine(primerNivel, "tramites");
        string carpeta = Path.GetFullPath(Path.Combine(segundoNivel, partes[2]));
        string ruta = Path.GetFullPath(Path.Combine(carpeta, archivo));
        var comparacion = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!ruta.StartsWith(carpeta + Path.DirectorySeparatorChar, comparacion) || !System.IO.File.Exists(ruta)) return null;
        // Rechaza enlaces simbólicos y junctions dentro del árbol de documentos.
        foreach (string componente in new[] { baseRaiz, primerNivel, segundoNivel, carpeta, ruta })
            if ((System.IO.File.GetAttributes(componente) & FileAttributes.ReparsePoint) != 0) return null;
        return ruta;
    }

    private SqlConnection NuevaConexion() => new(_configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("No se configuró DefaultConnection."));
    private static string Texto(SqlDataReader lector, string campo) => lector[campo] == DBNull.Value ? string.Empty : lector[campo]?.ToString() ?? string.Empty;
}
