using AsadaSJM.Data;
using AsadaSJM.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AsadaSJM.Controllers;

[Authorize(Roles = "Administrador,Operativo")]
public class RecibosController : Controller
{
    private readonly ApplicationDbContext _context;

    public RecibosController(ApplicationDbContext context)
    {
        _context = context;
    }

    #region Index
    public async Task<IActionResult> Index()
    {
        ViewBag.Abonados = await ObtenerAbonados();

        var recibos = await _context.Recibos
            .Include(r => r.Abonado)
            .OrderByDescending(r => r.FechaEmision)
            .ToListAsync();

        return View(recibos);
    }
    #endregion

    #region Emitir Recibo
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EmitirRecibo(int idAbonado, string periodo, decimal consumoM3, DateTime fechaVencimiento)
    {
        if (string.IsNullOrWhiteSpace(periodo) || consumoM3 < 0)
        {
            TempData["Error"] = "Verifica el período y el consumo ingresado.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var resultados = await _context.Database
                .SqlQueryRaw<ReciboEmitidoDTO>(
                    "EXEC [dbo].[SP_EmitirReciboAbonado] @IdAbonado = {0}, @Periodo = {1}, @ConsumoM3 = {2}, @FechaVencimiento = {3}",
                    idAbonado,
                    periodo.Trim(),
                    consumoM3,
                    fechaVencimiento.Date)
                .ToListAsync();

            var resultado = resultados.FirstOrDefault();

            TempData["Mensaje"] = resultado is not null
                ? $"Recibo #{resultado.IdRecibo} emitido por ₡{resultado.Monto:N2}."
                : "Recibo emitido correctamente.";
        }
        catch (SqlException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }
    #endregion

    private async Task<List<SelectListItem>> ObtenerAbonados()
    {
        var abonados = new List<SelectListItem>();
        var cadenaConexion = _context.Database.GetConnectionString();

        await using var conexion = new SqlConnection(cadenaConexion);
        await conexion.OpenAsync();

        await using var comando = new SqlCommand(@"
            SELECT
            a.IdAbonado,
            COALESCE(
                NULLIF(
                    LTRIM(RTRIM(CONCAT_WS(' ',
                        NULLIF(LTRIM(RTRIM(u.Nombres)), ''),
                        NULLIF(LTRIM(RTRIM(u.PrimerApellido)), ''),
                        NULLIF(LTRIM(RTRIM(u.SegundoApellido)), '')
                    ))),
                    ''
                ),
                a.NIS
            ) AS Texto
        FROM dbo.ABONADO AS a
        INNER JOIN dbo.USUARIO AS u
            ON u.IdUsuario = a.IdUsuario
        ORDER BY Texto;", conexion);

        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            abonados.Add(new SelectListItem
            {
                Value = lector.GetInt32(0).ToString(),
                Text = lector.GetString(1)
            });
        }

        return abonados;
    }
}