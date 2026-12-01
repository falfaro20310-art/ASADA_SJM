using AsadaSJM.Data;
using AsadaSJM.Models;
using AsadaSJM.Models.ViewModels;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using MimeKit;
using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

namespace AsadaSJM.Controllers;

[Authorize(Roles = "Administrador,Operativo")]
public class AbonadosController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IDataProtector _protector;

    private const string ContrasenaInicialPruebas = "123456";

    private static readonly string[] EncabezadosRequeridos =
    {
        "Nombres",
        "PrimerApellido",
        "SegundoApellido",
        "Identificacion",
        "Telefono",
        "Correo",
        "NIS",
        "NumeroPaja",
        "NumeroFinca",
        "NumeroPlano",
        "Direccion",
        "Tarifa",
        "Sector"
    };

    public AbonadosController(
        ApplicationDbContext context,
        IConfiguration configuration,
        IDataProtectionProvider dataProtectionProvider)
    {
        _context = context;
        _configuration = configuration;
        _protector = dataProtectionProvider.CreateProtector(
            "AsadaSJM.ConfiguracionCorreo.Password");
    }


    // =========================================================
    // LISTADO DE ABONADOS
    // =========================================================

    public async Task<IActionResult> Index(string? buscar)
    {
        var abonados = new List<AbonadoListadoViewModel>();

        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return View(abonados);
        }

        using SqlConnection connection =
            new SqlConnection(connectionString);

        const string consulta = @"
            SELECT
                a.IdAbonado,
                a.IdUsuario,
                a.NIS,
                a.NumeroPaja,
                a.NumeroFinca,
                a.NumeroPlano,
                a.Direccion,
                a.IdTarifa,
                a.IdSector,
                LTRIM(RTRIM(CONCAT(
                    u.Nombres, ' ',
                    u.PrimerApellido, ' ',
                    ISNULL(u.SegundoApellido, '')
                ))) AS NombreCompleto,
                u.Identificacion,
                u.CorreoElectronico,
                t.Nombre AS TarifaNombre,
                s.Nombre AS SectorNombre
            FROM ABONADO AS a
            INNER JOIN USUARIO AS u
                ON u.IdUsuario = a.IdUsuario
            INNER JOIN TARIFA AS t
                ON t.IdTarifa = a.IdTarifa
            INNER JOIN SECTOR AS s
                ON s.IdSector = a.IdSector
            WHERE
                @Buscar IS NULL
                OR a.NIS LIKE @BuscarLike
                OR a.NumeroPaja LIKE @BuscarLike
                OR a.NumeroFinca LIKE @BuscarLike
                OR a.NumeroPlano LIKE @BuscarLike
                OR a.Direccion LIKE @BuscarLike
                OR u.Nombres LIKE @BuscarLike
                OR u.PrimerApellido LIKE @BuscarLike
                OR u.SegundoApellido LIKE @BuscarLike
                OR u.Identificacion LIKE @BuscarLike
                OR u.CorreoElectronico LIKE @BuscarLike
                OR LTRIM(RTRIM(CONCAT(
                    u.Nombres, ' ',
                    u.PrimerApellido, ' ',
                    ISNULL(u.SegundoApellido, '')
                ))) LIKE @BuscarLike
            ORDER BY
                u.PrimerApellido,
                u.SegundoApellido,
                u.Nombres,
                a.NIS;";

        using SqlCommand command =
            new SqlCommand(consulta, connection);

        if (string.IsNullOrWhiteSpace(buscar))
        {
            command.Parameters.Add(
                "@Buscar",
                SqlDbType.VarChar,
                200).Value = DBNull.Value;

            command.Parameters.Add(
                "@BuscarLike",
                SqlDbType.VarChar,
                210).Value = DBNull.Value;
        }
        else
        {
            string textoBusqueda = buscar.Trim();

            command.Parameters.Add(
                "@Buscar",
                SqlDbType.VarChar,
                200).Value = textoBusqueda;

            command.Parameters.Add(
                "@BuscarLike",
                SqlDbType.VarChar,
                210).Value = $"%{textoBusqueda}%";
        }

        await connection.OpenAsync();

        using SqlDataReader reader =
            await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            abonados.Add(
                new AbonadoListadoViewModel
                {
                    IdAbonado = Convert.ToInt32(reader["IdAbonado"]),
                    IdUsuario = Convert.ToInt32(reader["IdUsuario"]),
                    NombreCompleto = reader["NombreCompleto"]?.ToString() ?? "",
                    Identificacion = reader["Identificacion"]?.ToString() ?? "",
                    CorreoElectronico = reader["CorreoElectronico"]?.ToString() ?? "",
                    NIS = reader["NIS"]?.ToString() ?? "",
                    NumeroPaja = reader["NumeroPaja"]?.ToString() ?? "",
                    NumeroFinca = reader["NumeroFinca"] == DBNull.Value ? null : reader["NumeroFinca"].ToString(),
                    NumeroPlano = reader["NumeroPlano"] == DBNull.Value ? null : reader["NumeroPlano"].ToString(),
                    Direccion = reader["Direccion"]?.ToString() ?? "",
                    IdTarifa = Convert.ToInt32(reader["IdTarifa"]),
                    TarifaNombre = reader["TarifaNombre"]?.ToString() ?? "",
                    IdSector = Convert.ToInt32(reader["IdSector"]),
                    SectorNombre = reader["SectorNombre"]?.ToString() ?? ""
                });
        }

        ViewData["Buscar"] = buscar;

        return View(abonados);
    }

    // =========================================================
    // IMPORTAR ABONADOS - GET
    // =========================================================

    [HttpGet]
    [Authorize(Roles = "Administrador")]
    public IActionResult Importar()
    {
        return View();
    }


    // =========================================================
    // IMPORTAR ABONADOS - POST
    // MU-02
    // =========================================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Importar(IFormFile? archivo)
    {
        // -----------------------------------------------------
        // 1. Validar archivo
        // -----------------------------------------------------

        if (archivo == null || archivo.Length == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                "Debe seleccionar un archivo.");

            return View();
        }

        if (archivo.Length > 10 * 1024 * 1024)
        {
            ModelState.AddModelError(
                string.Empty,
                "El archivo no puede superar los 10 MB.");

            return View();
        }

        string extension =
            Path.GetExtension(archivo.FileName)
                .ToLowerInvariant();

        if (extension != ".xlsx" &&
            extension != ".csv")
        {
            ModelState.AddModelError(
                string.Empty,
                "Solo se permiten archivos Excel (.xlsx) o CSV (.csv).");

            return View();
        }

        // -----------------------------------------------------
        // 2. Leer archivo
        // -----------------------------------------------------

        List<FilaImportacionAbonado> filas;

        try
        {
            filas = extension == ".xlsx"
                ? LeerExcel(archivo)
                : await LeerCsvAsync(archivo);
        }
        catch (InvalidDataException ex)
        {
            ModelState.AddModelError(
                string.Empty,
                ex.Message);

            return View();
        }
        catch
        {
            ModelState.AddModelError(
                string.Empty,
                "No fue posible leer el archivo seleccionado.");

            return View();
        }

        if (filas.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                "El archivo no contiene abonados para importar.");

            return View();
        }

        // -----------------------------------------------------
        // 3. Obtener conexión
        // -----------------------------------------------------

        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ModelState.AddModelError(
                string.Empty,
                "No se encontró la conexión a la base de datos.");

            return View();
        }

        using SqlConnection connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync();

        // -----------------------------------------------------
        // 4. Cargar catálogos
        // -----------------------------------------------------

        Dictionary<string, int> tarifas =
            await CargarCatalogoAsync(
                connection,
                "SELECT IdTarifa, Nombre FROM TARIFA WHERE Estado = 1;",
                "IdTarifa");

        Dictionary<string, int> sectores =
            await CargarCatalogoAsync(
                connection,
                "SELECT IdSector, Nombre FROM SECTOR WHERE Estado = 1;",
                "IdSector");

        // -----------------------------------------------------
        // 5. Verificar ROL-ABONADO
        // -----------------------------------------------------

        const string consultaRol = @"
            SELECT COUNT(*)
            FROM AspNetRoles
            WHERE Id = 'ROL-ABONADO'
              AND Name = 'Abonado';";

        using (SqlCommand commandRol =
            new SqlCommand(consultaRol, connection))
        {
            int existeRol =
                Convert.ToInt32(
                    await commandRol.ExecuteScalarAsync());

            if (existeRol == 0)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "No se encontró el rol Abonado en la base de datos.");

                return View();
            }
        }

        // -----------------------------------------------------
        // 6. Cargar datos ya existentes
        // -----------------------------------------------------

        HashSet<string> correosExistentes =
            await CargarValoresAsync(
                connection,
                @"
                SELECT Email
                FROM AspNetUsers
                WHERE Email IS NOT NULL

                UNION

                SELECT CorreoElectronico
                FROM USUARIO
                WHERE CorreoElectronico IS NOT NULL;");

        HashSet<string> identificacionesExistentes =
            await CargarValoresAsync(
                connection,
                "SELECT Identificacion FROM USUARIO;");

        HashSet<string> nisExistentes =
            await CargarValoresAsync(
                connection,
                "SELECT NIS FROM ABONADO;");

        HashSet<string> pajasExistentes =
            await CargarValoresAsync(
                connection,
                "SELECT NumeroPaja FROM ABONADO;");

        // -----------------------------------------------------
        // 7. Validar todas las filas antes de insertar
        // -----------------------------------------------------

        var errores = new List<string>();

        var correosArchivo =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        var identificacionesArchivo =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        var nisArchivo =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        var pajasArchivo =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        foreach (FilaImportacionAbonado fila in filas)
        {
            ValidarFilaBasica(
                fila,
                errores);

            if (!string.IsNullOrWhiteSpace(fila.Correo))
            {
                if (correosExistentes.Contains(fila.Correo))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el correo '{fila.Correo}' ya está registrado.");
                }

                if (!correosArchivo.Add(fila.Correo))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el correo '{fila.Correo}' está repetido dentro del archivo.");
                }
            }

            if (!string.IsNullOrWhiteSpace(fila.Identificacion))
            {
                if (identificacionesExistentes.Contains(
                    fila.Identificacion))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: la identificación '{fila.Identificacion}' ya está registrada.");
                }

                if (!identificacionesArchivo.Add(
                    fila.Identificacion))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: la identificación '{fila.Identificacion}' está repetida dentro del archivo.");
                }
            }

            if (!string.IsNullOrWhiteSpace(fila.NIS))
            {
                if (nisExistentes.Contains(fila.NIS))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el NIS '{fila.NIS}' ya está registrado.");
                }

                if (!nisArchivo.Add(fila.NIS))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el NIS '{fila.NIS}' está repetido dentro del archivo.");
                }
            }

            if (!string.IsNullOrWhiteSpace(fila.NumeroPaja))
            {
                if (pajasExistentes.Contains(
                    fila.NumeroPaja))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el número de paja '{fila.NumeroPaja}' ya está registrado.");
                }

                if (!pajasArchivo.Add(
                    fila.NumeroPaja))
                {
                    errores.Add(
                        $"Fila {fila.NumeroFila}: el número de paja '{fila.NumeroPaja}' está repetido dentro del archivo.");
                }
            }

            if (!string.IsNullOrWhiteSpace(fila.Tarifa) &&
                !tarifas.ContainsKey(fila.Tarifa))
            {
                errores.Add(
                    $"Fila {fila.NumeroFila}: la tarifa '{fila.Tarifa}' no existe o está inactiva.");
            }

            if (!string.IsNullOrWhiteSpace(fila.Sector) &&
                !sectores.ContainsKey(fila.Sector))
            {
                errores.Add(
                    $"Fila {fila.NumeroFila}: el sector '{fila.Sector}' no existe o está inactivo.");
            }
        }

        if (errores.Count > 0)
        {
            foreach (string error in errores.Take(20))
            {
                ModelState.AddModelError(
                    string.Empty,
                    error);
            }

            if (errores.Count > 20)
            {
                ModelState.AddModelError(
                    string.Empty,
                    $"Se encontraron {errores.Count} errores. Se muestran los primeros 20.");
            }

            return View();
        }

        // -----------------------------------------------------
        // 8. Iniciar transacción
        // -----------------------------------------------------

        using SqlTransaction transaction =
            connection.BeginTransaction();

        try
        {
            int importados = 0;

            foreach (FilaImportacionAbonado fila in filas)
            {
                string idNetUser =
                    Guid.NewGuid().ToString();

                string passwordHash =
                    BCrypt.Net.BCrypt.HashPassword(
                        ContrasenaInicialPruebas);

                string securityStamp =
                    Guid.NewGuid().ToString();

                // ---------------------------------------------
                // AspNetUsers
                // ---------------------------------------------

                const string insertarAspNetUser = @"
                    INSERT INTO AspNetUsers
                    (
                        Id,
                        Email,
                        EmailConfirmed,
                        PasswordHash,
                        SecurityStamp,
                        PhoneNumber,
                        PhoneNumberConfirmed,
                        TwoFactorEnabled,
                        LockoutEndDateUtc,
                        LockoutEnabled,
                        AccessFailedCount,
                        UserName
                    )
                    VALUES
                    (
                        @Id,
                        @Correo,
                        1,
                        @PasswordHash,
                        @SecurityStamp,
                        @Telefono,
                        0,
                        0,
                        NULL,
                        1,
                        0,
                        @Correo
                    );";

                using (SqlCommand command =
                    new SqlCommand(
                        insertarAspNetUser,
                        connection,
                        transaction))
                {
                    command.Parameters.Add(
                        "@Id",
                        SqlDbType.NVarChar,
                        128).Value = idNetUser;

                    command.Parameters.Add(
                        "@Correo",
                        SqlDbType.NVarChar,
                        256).Value = fila.Correo;

                    command.Parameters.Add(
                        "@PasswordHash",
                        SqlDbType.NVarChar,
                        -1).Value = passwordHash;

                    command.Parameters.Add(
                        "@SecurityStamp",
                        SqlDbType.NVarChar,
                        -1).Value = securityStamp;

                    command.Parameters.Add(
                        "@Telefono",
                        SqlDbType.NVarChar,
                        -1).Value = fila.Telefono;

                    await command.ExecuteNonQueryAsync();
                }

                // ---------------------------------------------
                // USUARIO
                // ---------------------------------------------

                const string insertarUsuario = @"
                    INSERT INTO USUARIO
                    (
                        IdNetUser,
                        Nombres,
                        PrimerApellido,
                        SegundoApellido,
                        Identificacion,
                        CorreoElectronico,
                        Telefono,
                        FechaDeRegistro,
                        FechaDeModificacion,
                        Estado
                    )
                    OUTPUT INSERTED.IdUsuario
                    VALUES
                    (
                        @IdNetUser,
                        @Nombres,
                        @PrimerApellido,
                        @SegundoApellido,
                        @Identificacion,
                        @Correo,
                        @Telefono,
                        GETDATE(),
                        NULL,
                        1
                    );";

                int idUsuario;

                using (SqlCommand command =
                    new SqlCommand(
                        insertarUsuario,
                        connection,
                        transaction))
                {
                    command.Parameters.Add(
                        "@IdNetUser",
                        SqlDbType.NVarChar,
                        128).Value = idNetUser;

                    command.Parameters.Add(
                        "@Nombres",
                        SqlDbType.VarChar,
                        100).Value = fila.Nombres;

                    command.Parameters.Add(
                        "@PrimerApellido",
                        SqlDbType.VarChar,
                        100).Value = fila.PrimerApellido;

                    command.Parameters.Add(
                        "@SegundoApellido",
                        SqlDbType.VarChar,
                        100).Value = fila.SegundoApellido;

                    command.Parameters.Add(
                        "@Identificacion",
                        SqlDbType.VarChar,
                        20).Value = fila.Identificacion;

                    command.Parameters.Add(
                        "@Correo",
                        SqlDbType.VarChar,
                        200).Value = fila.Correo;

                    command.Parameters.Add(
                        "@Telefono",
                        SqlDbType.VarChar,
                        20).Value = fila.Telefono;

                    idUsuario =
                        Convert.ToInt32(
                            await command.ExecuteScalarAsync());
                }

                // ---------------------------------------------
                // AspNetUserRoles
                // ---------------------------------------------

                const string insertarRol = @"
                    INSERT INTO AspNetUserRoles
                    (
                        UserId,
                        RoleId
                    )
                    VALUES
                    (
                        @UserId,
                        'ROL-ABONADO'
                    );";

                using (SqlCommand command =
                    new SqlCommand(
                        insertarRol,
                        connection,
                        transaction))
                {
                    command.Parameters.Add(
                        "@UserId",
                        SqlDbType.NVarChar,
                        128).Value = idNetUser;

                    await command.ExecuteNonQueryAsync();
                }

                // ---------------------------------------------
                // ABONADO
                // ---------------------------------------------

                const string insertarAbonado = @"
                    INSERT INTO ABONADO
                    (
                        IdUsuario,
                        NIS,
                        NumeroPaja,
                        NumeroFinca,
                        NumeroPlano,
                        Direccion,
                        IdTarifa,
                        IdSector,
                        Estado
                    )
                    VALUES
                    (
                        @IdUsuario,
                        @NIS,
                        @NumeroPaja,
                        @NumeroFinca,
                        @NumeroPlano,
                        @Direccion,
                        @IdTarifa,
                        @IdSector,
                        1
                    );";

                using (SqlCommand command =
                    new SqlCommand(
                        insertarAbonado,
                        connection,
                        transaction))
                {
                    command.Parameters.Add(
                        "@IdUsuario",
                        SqlDbType.Int).Value = idUsuario;

                    command.Parameters.Add(
                        "@NIS",
                        SqlDbType.VarChar,
                        30).Value = fila.NIS;

                    command.Parameters.Add(
                        "@NumeroPaja",
                        SqlDbType.VarChar,
                        30).Value = fila.NumeroPaja;

                    command.Parameters.Add(
                        "@NumeroFinca",
                        SqlDbType.VarChar,
                        30).Value =
                            string.IsNullOrWhiteSpace(
                                fila.NumeroFinca)
                                ? DBNull.Value
                                : fila.NumeroFinca;

                    command.Parameters.Add(
                        "@NumeroPlano",
                        SqlDbType.VarChar,
                        30).Value =
                            string.IsNullOrWhiteSpace(
                                fila.NumeroPlano)
                                ? DBNull.Value
                                : fila.NumeroPlano;

                    command.Parameters.Add(
                        "@Direccion",
                        SqlDbType.VarChar,
                        500).Value = fila.Direccion;

                    command.Parameters.Add(
                        "@IdTarifa",
                        SqlDbType.Int).Value =
                            tarifas[fila.Tarifa];

                    command.Parameters.Add(
                        "@IdSector",
                        SqlDbType.Int).Value =
                            sectores[fila.Sector];

                    await command.ExecuteNonQueryAsync();
                }

                importados++;
            }

            transaction.Commit();

            TempData["ImportacionExitosa"] =
                $"Se importaron correctamente {importados} abonado(s). " +
                $"La contraseña inicial de prueba es {ContrasenaInicialPruebas}.";

            return RedirectToAction(nameof(Index));
        }
        catch
        {
            try
            {
                transaction.Rollback();
            }
            catch
            {
            }

            ModelState.AddModelError(
                string.Empty,
                "Ocurrió un error durante la importación. No se guardó ningún abonado.");

            return View();
        }
    }


    // =========================================================
    // REGISTRAR ABONADO
    // Crea usuario, asigna rol Abonado, crea ABONADO y envía
    // un enlace de activación para que el usuario defina su clave.
    // =========================================================

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await CargarCatalogosCrearAsync();
        return View(new CrearAbonadoViewModel());
    }


    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CrearAbonadoViewModel modelo)
    {
        if (!ModelState.IsValid)
        {
            await CargarCatalogosCrearAsync(
                modelo.IdTarifa,
                modelo.IdSector);

            return View(modelo);
        }

        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ModelState.AddModelError(
                string.Empty,
                "No se encontró la conexión a la base de datos.");

            await CargarCatalogosCrearAsync(
                modelo.IdTarifa,
                modelo.IdSector);

            return View(modelo);
        }

        string nombres = modelo.Nombres.Trim();
        string primerApellido = modelo.PrimerApellido.Trim();
        string segundoApellido = modelo.SegundoApellido.Trim();
        string identificacion = modelo.Identificacion.Trim();
        string telefono = modelo.Telefono.Trim();
        string correo = modelo.Correo.Trim().ToLowerInvariant();
        string nis = modelo.NIS.Trim();
        string numeroPaja = modelo.NumeroPaja.Trim();

        using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();

        using SqlTransaction transaction = connection.BeginTransaction();

        try
        {
            // -------------------------------------------------
            // Validar NIS y número de paja
            // -------------------------------------------------

            const string validarAbonado = @"
                SELECT
                    (SELECT COUNT(*) FROM ABONADO WHERE NIS = @NIS) AS NISDuplicado,
                    (SELECT COUNT(*) FROM ABONADO WHERE NumeroPaja = @NumeroPaja) AS PajaDuplicada;";

            using (SqlCommand command = new(validarAbonado, connection, transaction))
            {
                command.Parameters.Add("@NIS", SqlDbType.VarChar, 30).Value = nis;
                command.Parameters.Add("@NumeroPaja", SqlDbType.VarChar, 30).Value = numeroPaja;

                using SqlDataReader reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    if (Convert.ToInt32(reader["NISDuplicado"]) > 0)
                    {
                        ModelState.AddModelError(
                            nameof(modelo.NIS),
                            "Ya existe un abonado con ese NIS.");
                    }

                    if (Convert.ToInt32(reader["PajaDuplicada"]) > 0)
                    {
                        ModelState.AddModelError(
                            nameof(modelo.NumeroPaja),
                            "Ya existe un abonado con ese número de paja.");
                    }
                }
            }

            // -------------------------------------------------
            // Validar correo e identificación
            // -------------------------------------------------

            const string validarUsuario = @"
                SELECT
                    (SELECT COUNT(*) FROM AspNetUsers WHERE LOWER(Email) = LOWER(@Correo)) AS CorreoDuplicado,
                    (SELECT COUNT(*) FROM USUARIO WHERE Identificacion = @Identificacion) AS IdentificacionDuplicada;";

            using (SqlCommand command = new(validarUsuario, connection, transaction))
            {
                command.Parameters.Add("@Correo", SqlDbType.NVarChar, 256).Value = correo;
                command.Parameters.Add("@Identificacion", SqlDbType.VarChar, 20).Value = identificacion;

                using SqlDataReader reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    if (Convert.ToInt32(reader["CorreoDuplicado"]) > 0)
                    {
                        ModelState.AddModelError(
                            nameof(modelo.Correo),
                            "Ya existe un usuario registrado con ese correo.");
                    }

                    if (Convert.ToInt32(reader["IdentificacionDuplicada"]) > 0)
                    {
                        ModelState.AddModelError(
                            nameof(modelo.Identificacion),
                            "Ya existe un usuario registrado con esa identificación.");
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                transaction.Rollback();

                await CargarCatalogosCrearAsync(
                    modelo.IdTarifa,
                    modelo.IdSector);

                return View(modelo);
            }

            // -------------------------------------------------
            // Validar que exista el rol Abonado
            // -------------------------------------------------

            const string validarRol = @"
                SELECT COUNT(*)
                FROM AspNetRoles
                WHERE Id = 'ROL-ABONADO'
                  AND Name = 'Abonado';";

            using (SqlCommand command = new(validarRol, connection, transaction))
            {
                int existeRol = Convert.ToInt32(await command.ExecuteScalarAsync());

                if (existeRol == 0)
                {
                    throw new InvalidOperationException(
                        "No se encontró el rol Abonado en la base de datos.");
                }
            }

            // -------------------------------------------------
            // Crear credenciales internas
            // La contraseña aleatoria nunca se muestra ni se envía.
            // -------------------------------------------------

            string idNetUser = Guid.NewGuid().ToString();

            string contrasenaTemporal =
                WebEncoders.Base64UrlEncode(
                    RandomNumberGenerator.GetBytes(48));

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(contrasenaTemporal);

            string securityStamp = Guid.NewGuid().ToString();

            const string insertarAspNetUser = @"
                INSERT INTO AspNetUsers
                (
                    Id,
                    Email,
                    EmailConfirmed,
                    PasswordHash,
                    SecurityStamp,
                    PhoneNumber,
                    PhoneNumberConfirmed,
                    TwoFactorEnabled,
                    LockoutEndDateUtc,
                    LockoutEnabled,
                    AccessFailedCount,
                    UserName
                )
                VALUES
                (
                    @Id,
                    @Correo,
                    1,
                    @PasswordHash,
                    @SecurityStamp,
                    @Telefono,
                    0,
                    0,
                    NULL,
                    1,
                    0,
                    @Correo
                );";

            using (SqlCommand command = new(insertarAspNetUser, connection, transaction))
            {
                command.Parameters.Add("@Id", SqlDbType.NVarChar, 128).Value = idNetUser;
                command.Parameters.Add("@Correo", SqlDbType.NVarChar, 256).Value = correo;
                command.Parameters.Add("@PasswordHash", SqlDbType.NVarChar, -1).Value = passwordHash;
                command.Parameters.Add("@SecurityStamp", SqlDbType.NVarChar, -1).Value = securityStamp;
                command.Parameters.Add("@Telefono", SqlDbType.NVarChar, -1).Value = telefono;

                await command.ExecuteNonQueryAsync();
            }

            // -------------------------------------------------
            // Crear USUARIO
            // -------------------------------------------------

            const string insertarUsuario = @"
                INSERT INTO USUARIO
                (
                    IdNetUser,
                    Nombres,
                    PrimerApellido,
                    SegundoApellido,
                    Identificacion,
                    CorreoElectronico,
                    Telefono,
                    FechaDeRegistro,
                    FechaDeModificacion,
                    Estado
                )
                OUTPUT INSERTED.IdUsuario
                VALUES
                (
                    @IdNetUser,
                    @Nombres,
                    @PrimerApellido,
                    @SegundoApellido,
                    @Identificacion,
                    @Correo,
                    @Telefono,
                    GETDATE(),
                    NULL,
                    1
                );";

            int idUsuario;

            using (SqlCommand command = new(insertarUsuario, connection, transaction))
            {
                command.Parameters.Add("@IdNetUser", SqlDbType.NVarChar, 128).Value = idNetUser;
                command.Parameters.Add("@Nombres", SqlDbType.VarChar, 100).Value = nombres;
                command.Parameters.Add("@PrimerApellido", SqlDbType.VarChar, 100).Value = primerApellido;
                command.Parameters.Add("@SegundoApellido", SqlDbType.VarChar, 100).Value = segundoApellido;
                command.Parameters.Add("@Identificacion", SqlDbType.VarChar, 20).Value = identificacion;
                command.Parameters.Add("@Correo", SqlDbType.VarChar, 200).Value = correo;
                command.Parameters.Add("@Telefono", SqlDbType.VarChar, 20).Value = telefono;

                idUsuario = Convert.ToInt32(await command.ExecuteScalarAsync());
            }

            // -------------------------------------------------
            // Asignar rol Abonado
            // -------------------------------------------------

            const string insertarRol = @"
                INSERT INTO AspNetUserRoles
                (
                    UserId,
                    RoleId
                )
                VALUES
                (
                    @UserId,
                    'ROL-ABONADO'
                );";

            using (SqlCommand command = new(insertarRol, connection, transaction))
            {
                command.Parameters.Add("@UserId", SqlDbType.NVarChar, 128).Value = idNetUser;
                await command.ExecuteNonQueryAsync();
            }

            // -------------------------------------------------
            // Crear ABONADO
            // -------------------------------------------------

            const string insertarAbonado = @"
                INSERT INTO ABONADO
                (
                    IdUsuario,
                    NIS,
                    NumeroPaja,
                    NumeroFinca,
                    NumeroPlano,
                    Direccion,
                    IdTarifa,
                    IdSector,
                    Estado
                )
                VALUES
                (
                    @IdUsuario,
                    @NIS,
                    @NumeroPaja,
                    @NumeroFinca,
                    @NumeroPlano,
                    @Direccion,
                    @IdTarifa,
                    @IdSector,
                    1
                );";

            using (SqlCommand command = new(insertarAbonado, connection, transaction))
            {
                command.Parameters.Add("@IdUsuario", SqlDbType.Int).Value = idUsuario;
                command.Parameters.Add("@NIS", SqlDbType.VarChar, 30).Value = nis;
                command.Parameters.Add("@NumeroPaja", SqlDbType.VarChar, 30).Value = numeroPaja;
                command.Parameters.Add("@NumeroFinca", SqlDbType.VarChar, 30).Value =
                    string.IsNullOrWhiteSpace(modelo.NumeroFinca)
                        ? DBNull.Value
                        : modelo.NumeroFinca.Trim();
                command.Parameters.Add("@NumeroPlano", SqlDbType.VarChar, 30).Value =
                    string.IsNullOrWhiteSpace(modelo.NumeroPlano)
                        ? DBNull.Value
                        : modelo.NumeroPlano.Trim();
                command.Parameters.Add("@Direccion", SqlDbType.VarChar, 500).Value = modelo.Direccion.Trim();
                command.Parameters.Add("@IdTarifa", SqlDbType.Int).Value = modelo.IdTarifa;
                command.Parameters.Add("@IdSector", SqlDbType.Int).Value = modelo.IdSector;

                await command.ExecuteNonQueryAsync();
            }

            transaction.Commit();

            // -------------------------------------------------
            // Generar enlace y enviar correo de bienvenida
            // El alta del abonado no se revierte si falla el correo.
            // -------------------------------------------------

            bool correoEnviado = false;

            try
            {
                string token = await CrearTokenActivacionAsync(correo);

                await EnviarCorreoBienvenidaAsync(
                    correo,
                    nombres,
                    token);

                correoEnviado = true;
            }
            catch
            {
                correoEnviado = false;
            }

            if (correoEnviado)
            {
                TempData["Mensaje"] =
                    "El abonado fue registrado correctamente. Se envió un correo de bienvenida para que cree su contraseña.";
            }
            else
            {
                TempData["Mensaje"] =
                    "El abonado fue registrado correctamente.";

                TempData["Advertencia"] =
                    "La cuenta fue creada, pero no fue posible enviar el correo de bienvenida.";
            }

            return RedirectToAction(nameof(Index));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            try
            {
                transaction.Rollback();
            }
            catch
            {
            }

            ModelState.AddModelError(
                string.Empty,
                "No fue posible registrar el abonado porque uno de los datos únicos ya existe.");
        }
        catch (Exception ex)
        {
            try
            {
                transaction.Rollback();
            }
            catch
            {
            }

            ModelState.AddModelError(
                string.Empty,
                $"No fue posible registrar el abonado: {ex.Message}");
        }

        await CargarCatalogosCrearAsync(
            modelo.IdTarifa,
            modelo.IdSector);

        return View(modelo);
    }


    // =========================================================
    // CREAR TOKEN DE ACTIVACIÓN
    // Reutiliza el mecanismo de recuperación ya existente.
    // =========================================================

    private async Task<string> CrearTokenActivacionAsync(string correo)
    {
        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "No se encontró la conexión a la base de datos.");
        }

        byte[] tokenBytes = RandomNumberGenerator.GetBytes(32);
        string token = WebEncoders.Base64UrlEncode(tokenBytes);

        byte[] hash =
            SHA256.HashData(
                Encoding.UTF8.GetBytes(token));

        string tokenHash = Convert.ToHexString(hash);
        DateTime fechaExpiracion = DateTime.Now.AddHours(24);

        using SqlConnection connection = new(connectionString);

        using SqlCommand command =
            new("SP_CrearRecuperacionContrasena", connection);

        command.CommandType = CommandType.StoredProcedure;

        command.Parameters.AddWithValue("@Correo", correo);
        command.Parameters.AddWithValue("@TokenHash", tokenHash);
        command.Parameters.AddWithValue("@FechaExpiracion", fechaExpiracion);

        await connection.OpenAsync();

        object? resultadoObjeto = await command.ExecuteScalarAsync();

        int resultado =
            resultadoObjeto == null || resultadoObjeto == DBNull.Value
                ? 0
                : Convert.ToInt32(resultadoObjeto);

        if (resultado != 1)
        {
            throw new InvalidOperationException(
                "No fue posible generar el enlace de activación.");
        }

        return token;
    }


    // =========================================================
    // ENVIAR CORREO DE BIENVENIDA
    // =========================================================

    private async Task EnviarCorreoBienvenidaAsync(
        string correo,
        string nombre,
        string token)
    {
        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "No se encontró la conexión a la base de datos.");
        }

        string host = "";
        string username = "";
        string fromEmail = "";
        string fromName = "";
        string passwordEncriptado = "";
        int port = 587;

        using (SqlConnection connection = new(connectionString))
        using (SqlCommand command = new(
            @"SELECT
                  Host,
                  Port,
                  Username,
                  PasswordEncriptado,
                  FromEmail,
                  FromName
              FROM ConfiguracionCorreo
              WHERE Id = 1;",
            connection))
        {
            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                throw new InvalidOperationException(
                    "No existe configuración de correo.");
            }

            host = reader["Host"]?.ToString() ?? "";
            port = Convert.ToInt32(reader["Port"]);
            username = reader["Username"]?.ToString() ?? "";
            passwordEncriptado = reader["PasswordEncriptado"]?.ToString() ?? "";
            fromEmail = reader["FromEmail"]?.ToString() ?? "";
            fromName = reader["FromName"]?.ToString() ?? "";
        }

        string password = _protector.Unprotect(passwordEncriptado);

        string enlace =
            $"{Request.Scheme}://{Request.Host}" +
            "/Account/RestablecerContrasena" +
            $"?token={Uri.EscapeDataString(token)}";

        string nombreSeguro =
            System.Net.WebUtility.HtmlEncode(nombre);

        string correoSeguro =
            System.Net.WebUtility.HtmlEncode(correo);

        var mensaje = new MimeMessage();

        mensaje.From.Add(
            new MailboxAddress(
                fromName,
                fromEmail));

        mensaje.To.Add(
            MailboxAddress.Parse(correo));

        mensaje.Subject =
            "Bienvenido a la Oficina Virtual - ASADA SJM";

        mensaje.Body =
            new TextPart("html")
            {
                Text = $@"
<!DOCTYPE html>
<html>
<body style='font-family:Arial,sans-serif;color:#333;line-height:1.6;'>
    <h2 style='color:#004A99;'>
        Bienvenido a ASADA San José de la Montaña
    </h2>

    <p>Hola {nombreSeguro},</p>

    <p>
        Su cuenta de acceso a la Oficina Virtual de la ASADA
        San José de la Montaña ha sido creada correctamente.
    </p>

    <p>
        Para completar la activación de su cuenta,
        haga clic en el siguiente botón y cree su contraseña personal.
    </p>

    <p style='margin:30px 0;'>
        <a href='{enlace}'
           style='background:#004A99;color:#ffffff;padding:12px 20px;
                  text-decoration:none;border-radius:5px;display:inline-block;'>
            Crear mi contraseña
        </a>
    </p>

    <p>
        Este enlace estará disponible durante 24 horas
        y solo deberá utilizarse una vez.
    </p>

    <p>
        Su usuario para iniciar sesión será:
        <strong>{correoSeguro}</strong>
    </p>

    <p>
        Si usted no esperaba recibir este mensaje,
        comuníquese con la ASADA.
    </p>

    <hr />
    <small>ASADA San José de la Montaña</small>
</body>
</html>"
            };

        using var smtp = new MailKit.Net.Smtp.SmtpClient();

        await smtp.ConnectAsync(
            host,
            port,
            MailKit.Security.SecureSocketOptions.StartTls);

        await smtp.AuthenticateAsync(
            username,
            password);

        await smtp.SendAsync(mensaje);
        await smtp.DisconnectAsync(true);
    }


    // =========================================================
    // CATÁLOGOS PARA REGISTRAR ABONADO
    // =========================================================

    private async Task CargarCatalogosCrearAsync(
        int? idTarifaSeleccionada = null,
        int? idSectorSeleccionado = null)
    {
        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ViewBag.Tarifas = new List<SelectListItem>();
            ViewBag.Sectores = new List<SelectListItem>();
            return;
        }

        using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();

        ViewBag.Tarifas =
            await CargarOpcionesAsync(
                connection,
                @"
                    SELECT
                        IdTarifa AS Valor,
                        Nombre AS Texto
                    FROM TARIFA
                    WHERE Estado = 1
                       OR IdTarifa = @Seleccionado
                    ORDER BY Nombre;",
                idTarifaSeleccionada);

        ViewBag.Sectores =
            await CargarOpcionesAsync(
                connection,
                @"
                    SELECT
                        IdSector AS Valor,
                        Nombre AS Texto
                    FROM SECTOR
                    WHERE Estado = 1
                       OR IdSector = @Seleccionado
                    ORDER BY Nombre;",
                idSectorSeleccionado);
    }


    // =========================================================
    // EDITAR ABONADO
    // =========================================================

    public async Task<IActionResult> Edit(int? id)
    {
        if (id is null)
        {
            return NotFound();
        }

        var abonado =
            await _context.Abonados.FindAsync(id);

        if (abonado is null)
        {
            return NotFound();
        }

        await CargarCatalogosFormularioAsync(
            abonado.IdUsuario,
            abonado.IdTarifa,
            abonado.IdSector);

        return View(abonado);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id,
        [Bind("IdAbonado,IdUsuario,NIS,NumeroPaja,NumeroFinca,NumeroPlano,Direccion,IdTarifa,IdSector")]
        Abonado abonado)
    {
        if (id != abonado.IdAbonado)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            await CargarCatalogosFormularioAsync(
                abonado.IdUsuario,
                abonado.IdTarifa,
                abonado.IdSector);

            return View(abonado);
        }

        _context.Update(abonado);
        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }


    // =========================================================
    // CATÁLOGOS DEL FORMULARIO
    // =========================================================

    private async Task CargarCatalogosFormularioAsync(
        int? idUsuarioSeleccionado = null,
        int? idTarifaSeleccionada = null,
        int? idSectorSeleccionado = null)
    {
        string? connectionString =
            _configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            ViewBag.Usuarios = new List<SelectListItem>();
            ViewBag.Tarifas = new List<SelectListItem>();
            ViewBag.Sectores = new List<SelectListItem>();
            return;
        }

        using SqlConnection connection =
            new SqlConnection(connectionString);

        await connection.OpenAsync();

        ViewBag.Usuarios =
            await CargarOpcionesAsync(
                connection,
                @"
                    SELECT
                        IdUsuario AS Valor,
                        CONCAT(
                            Nombres, ' ',
                            PrimerApellido, ' ',
                            ISNULL(SegundoApellido, ''),
                            ' — ',
                            Identificacion,
                            CASE
                                WHEN NULLIF(LTRIM(RTRIM(CorreoElectronico)), '') IS NULL
                                    THEN ''
                                ELSE CONCAT(' — ', CorreoElectronico)
                            END
                        ) AS Texto
                    FROM USUARIO
                    WHERE Estado = 1
                       OR IdUsuario = @Seleccionado
                    ORDER BY PrimerApellido, SegundoApellido, Nombres;",
                idUsuarioSeleccionado);

        ViewBag.Tarifas =
            await CargarOpcionesAsync(
                connection,
                @"
                    SELECT
                        IdTarifa AS Valor,
                        Nombre AS Texto
                    FROM TARIFA
                    WHERE Estado = 1
                       OR IdTarifa = @Seleccionado
                    ORDER BY Nombre;",
                idTarifaSeleccionada);

        ViewBag.Sectores =
            await CargarOpcionesAsync(
                connection,
                @"
                    SELECT
                        IdSector AS Valor,
                        Nombre AS Texto
                    FROM SECTOR
                    WHERE Estado = 1
                       OR IdSector = @Seleccionado
                    ORDER BY Nombre;",
                idSectorSeleccionado);
    }

    private static async Task<List<SelectListItem>> CargarOpcionesAsync(
        SqlConnection connection,
        string consulta,
        int? seleccionado)
    {
        var opciones = new List<SelectListItem>();

        using SqlCommand command =
            new SqlCommand(consulta, connection);

        command.Parameters.Add(
            "@Seleccionado",
            SqlDbType.Int).Value =
                seleccionado.HasValue
                    ? seleccionado.Value
                    : DBNull.Value;

        using SqlDataReader reader =
            await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            int valor =
                Convert.ToInt32(reader["Valor"]);

            opciones.Add(
                new SelectListItem
                {
                    Value = valor.ToString(),
                    Text = reader["Texto"]?.ToString() ?? valor.ToString(),
                    Selected = seleccionado.HasValue && seleccionado.Value == valor
                });
        }

        return opciones;
    }

    // =========================================================
    // LEER EXCEL
    // =========================================================

    private static List<FilaImportacionAbonado> LeerExcel(
        IFormFile archivo)
    {
        var filas =
            new List<FilaImportacionAbonado>();

        using Stream stream =
            archivo.OpenReadStream();

        using var workbook =
            new XLWorkbook(stream);

        var worksheet =
            workbook.Worksheets.FirstOrDefault();

        if (worksheet == null)
        {
            throw new InvalidDataException(
                "El archivo Excel no contiene hojas.");
        }

        var mapa =
            new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var celda in
            worksheet.Row(1).CellsUsed())
        {
            string encabezado =
                celda.GetString().Trim();

            if (string.IsNullOrWhiteSpace(encabezado))
            {
                continue;
            }

            if (mapa.ContainsKey(encabezado))
            {
                throw new InvalidDataException(
                    $"El encabezado '{encabezado}' está repetido.");
            }

            mapa[encabezado] =
                celda.Address.ColumnNumber;
        }

        ValidarEncabezados(mapa.Keys);

        int ultimaFila =
            worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (int numeroFila = 2;
             numeroFila <= ultimaFila;
             numeroFila++)
        {
            var fila =
                new FilaImportacionAbonado
                {
                    NumeroFila = numeroFila,

                    Nombres =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Nombres"),

                    PrimerApellido =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "PrimerApellido"),

                    SegundoApellido =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "SegundoApellido"),

                    Identificacion =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Identificacion"),

                    Telefono =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Telefono"),

                    Correo =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Correo")
                            .ToLowerInvariant(),

                    NIS =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "NIS"),

                    NumeroPaja =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "NumeroPaja"),

                    NumeroFinca =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "NumeroFinca"),

                    NumeroPlano =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "NumeroPlano"),

                    Direccion =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Direccion"),

                    Tarifa =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Tarifa"),

                    Sector =
                        ObtenerExcel(
                            worksheet,
                            numeroFila,
                            mapa,
                            "Sector")
                };

            if (!FilaVacia(fila))
            {
                filas.Add(fila);
            }
        }

        return filas;
    }


    // =========================================================
    // LEER CSV
    // =========================================================

    private static async Task<List<FilaImportacionAbonado>>
        LeerCsvAsync(IFormFile archivo)
    {
        string delimitador;

        using (StreamReader reader =
            new StreamReader(
                archivo.OpenReadStream(),
                Encoding.UTF8,
                true))
        {
            string primeraLinea =
                await reader.ReadLineAsync() ?? "";

            int comas =
                primeraLinea.Count(c => c == ',');

            int puntoComas =
                primeraLinea.Count(c => c == ';');

            delimitador =
                puntoComas > comas
                    ? ";"
                    : ",";
        }

        var filas =
            new List<FilaImportacionAbonado>();

        using var parser =
            new TextFieldParser(
                archivo.OpenReadStream(),
                Encoding.UTF8,
                true);

        parser.TextFieldType =
            FieldType.Delimited;

        parser.SetDelimiters(delimitador);

        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = true;

        string[]? encabezados =
            parser.ReadFields();

        if (encabezados == null)
        {
            throw new InvalidDataException(
                "El archivo CSV no contiene encabezados.");
        }

        var mapa =
            new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

        for (int i = 0;
             i < encabezados.Length;
             i++)
        {
            string encabezado =
                encabezados[i].Trim();

            if (string.IsNullOrWhiteSpace(encabezado))
            {
                continue;
            }

            if (mapa.ContainsKey(encabezado))
            {
                throw new InvalidDataException(
                    $"El encabezado '{encabezado}' está repetido.");
            }

            mapa[encabezado] = i;
        }

        ValidarEncabezados(mapa.Keys);

        int numeroFila = 1;

        while (!parser.EndOfData)
        {
            numeroFila++;

            string[]? campos =
                parser.ReadFields();

            if (campos == null)
            {
                continue;
            }

            var fila =
                new FilaImportacionAbonado
                {
                    NumeroFila = numeroFila,

                    Nombres =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Nombres"),

                    PrimerApellido =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "PrimerApellido"),

                    SegundoApellido =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "SegundoApellido"),

                    Identificacion =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Identificacion"),

                    Telefono =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Telefono"),

                    Correo =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Correo")
                            .ToLowerInvariant(),

                    NIS =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "NIS"),

                    NumeroPaja =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "NumeroPaja"),

                    NumeroFinca =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "NumeroFinca"),

                    NumeroPlano =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "NumeroPlano"),

                    Direccion =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Direccion"),

                    Tarifa =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Tarifa"),

                    Sector =
                        ObtenerCsv(
                            campos,
                            mapa,
                            "Sector")
                };

            if (!FilaVacia(fila))
            {
                filas.Add(fila);
            }
        }

        return filas;
    }


    // =========================================================
    // VALIDACIONES
    // =========================================================

    private static void ValidarEncabezados(
        IEnumerable<string> encabezados)
    {
        var existentes =
            new HashSet<string>(
                encabezados,
                StringComparer.OrdinalIgnoreCase);

        var faltantes =
            EncabezadosRequeridos
                .Where(e => !existentes.Contains(e))
                .ToList();

        if (faltantes.Count > 0)
        {
            throw new InvalidDataException(
                "Faltan las siguientes columnas: " +
                string.Join(", ", faltantes) +
                ".");
        }
    }

    private static void ValidarFilaBasica(
        FilaImportacionAbonado fila,
        List<string> errores)
    {
        if (string.IsNullOrWhiteSpace(fila.Nombres))
            errores.Add(
                $"Fila {fila.NumeroFila}: Nombres es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.PrimerApellido))
            errores.Add(
                $"Fila {fila.NumeroFila}: PrimerApellido es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.SegundoApellido))
            errores.Add(
                $"Fila {fila.NumeroFila}: SegundoApellido es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.Identificacion))
            errores.Add(
                $"Fila {fila.NumeroFila}: Identificacion es obligatoria.");

        if (string.IsNullOrWhiteSpace(fila.Telefono))
            errores.Add(
                $"Fila {fila.NumeroFila}: Telefono es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.Correo))
        {
            errores.Add(
                $"Fila {fila.NumeroFila}: Correo es obligatorio.");
        }
        else if (!CorreoValido(fila.Correo))
        {
            errores.Add(
                $"Fila {fila.NumeroFila}: el correo '{fila.Correo}' no es válido.");
        }

        if (string.IsNullOrWhiteSpace(fila.NIS))
            errores.Add(
                $"Fila {fila.NumeroFila}: NIS es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.NumeroPaja))
            errores.Add(
                $"Fila {fila.NumeroFila}: NumeroPaja es obligatorio.");

        if (string.IsNullOrWhiteSpace(fila.Direccion))
            errores.Add(
                $"Fila {fila.NumeroFila}: Direccion es obligatoria.");

        if (string.IsNullOrWhiteSpace(fila.Tarifa))
            errores.Add(
                $"Fila {fila.NumeroFila}: Tarifa es obligatoria.");

        if (string.IsNullOrWhiteSpace(fila.Sector))
            errores.Add(
                $"Fila {fila.NumeroFila}: Sector es obligatorio.");

        ValidarLongitud(
            fila.Nombres,
            100,
            "Nombres",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.PrimerApellido,
            100,
            "PrimerApellido",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.SegundoApellido,
            100,
            "SegundoApellido",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.Identificacion,
            20,
            "Identificacion",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.Telefono,
            20,
            "Telefono",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.Correo,
            200,
            "Correo",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.NIS,
            30,
            "NIS",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.NumeroPaja,
            30,
            "NumeroPaja",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.NumeroFinca,
            30,
            "NumeroFinca",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.NumeroPlano,
            30,
            "NumeroPlano",
            fila.NumeroFila,
            errores);

        ValidarLongitud(
            fila.Direccion,
            500,
            "Direccion",
            fila.NumeroFila,
            errores);
    }

    private static void ValidarLongitud(
        string? valor,
        int longitudMaxima,
        string campo,
        int numeroFila,
        List<string> errores)
    {
        if (!string.IsNullOrEmpty(valor) &&
            valor.Length > longitudMaxima)
        {
            errores.Add(
                $"Fila {numeroFila}: {campo} supera los {longitudMaxima} caracteres permitidos.");
        }
    }

    private static bool CorreoValido(
        string correo)
    {
        try
        {
            var direccion =
                new MailAddress(correo);

            return string.Equals(
                direccion.Address,
                correo,
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }


    // =========================================================
    // AYUDANTES PARA ARCHIVOS
    // =========================================================

    private static string ObtenerExcel(
        IXLWorksheet worksheet,
        int fila,
        Dictionary<string, int> mapa,
        string columna)
    {
        return worksheet
            .Cell(fila, mapa[columna])
            .GetFormattedString()
            .Trim();
    }

    private static string ObtenerCsv(
        string[] campos,
        Dictionary<string, int> mapa,
        string columna)
    {
        int indice =
            mapa[columna];

        if (indice >= campos.Length)
        {
            return string.Empty;
        }

        return campos[indice].Trim();
    }

    private static bool FilaVacia(
        FilaImportacionAbonado fila)
    {
        return
            string.IsNullOrWhiteSpace(fila.Nombres) &&
            string.IsNullOrWhiteSpace(fila.PrimerApellido) &&
            string.IsNullOrWhiteSpace(fila.SegundoApellido) &&
            string.IsNullOrWhiteSpace(fila.Identificacion) &&
            string.IsNullOrWhiteSpace(fila.Telefono) &&
            string.IsNullOrWhiteSpace(fila.Correo) &&
            string.IsNullOrWhiteSpace(fila.NIS) &&
            string.IsNullOrWhiteSpace(fila.NumeroPaja) &&
            string.IsNullOrWhiteSpace(fila.NumeroFinca) &&
            string.IsNullOrWhiteSpace(fila.NumeroPlano) &&
            string.IsNullOrWhiteSpace(fila.Direccion) &&
            string.IsNullOrWhiteSpace(fila.Tarifa) &&
            string.IsNullOrWhiteSpace(fila.Sector);
    }


    // =========================================================
    // AYUDANTES PARA BASE DE DATOS
    // =========================================================

    private static async Task<Dictionary<string, int>>
        CargarCatalogoAsync(
            SqlConnection connection,
            string consulta,
            string columnaId)
    {
        var resultado =
            new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

        using SqlCommand command =
            new SqlCommand(
                consulta,
                connection);

        using SqlDataReader reader =
            await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            int id =
                Convert.ToInt32(
                    reader[columnaId]);

            string nombre =
                reader["Nombre"]?.ToString()?.Trim()
                ?? "";

            if (!string.IsNullOrWhiteSpace(nombre))
            {
                resultado[nombre] = id;
            }
        }

        return resultado;
    }

    private static async Task<HashSet<string>>
        CargarValoresAsync(
            SqlConnection connection,
            string consulta)
    {
        var resultado =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        using SqlCommand command =
            new SqlCommand(
                consulta,
                connection);

        using SqlDataReader reader =
            await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            if (!reader.IsDBNull(0))
            {
                string valor =
                    reader.GetValue(0)
                        .ToString()?
                        .Trim()
                    ?? "";

                if (!string.IsNullOrWhiteSpace(valor))
                {
                    resultado.Add(valor);
                }
            }
        }

        return resultado;
    }


    // =========================================================
    // MODELO INTERNO DE IMPORTACIÓN
    // =========================================================

    private sealed class FilaImportacionAbonado
    {
        public int NumeroFila { get; set; }

        public string Nombres { get; set; } = "";
        public string PrimerApellido { get; set; } = "";
        public string SegundoApellido { get; set; } = "";
        public string Identificacion { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Correo { get; set; } = "";

        public string NIS { get; set; } = "";
        public string NumeroPaja { get; set; } = "";
        public string NumeroFinca { get; set; } = "";
        public string NumeroPlano { get; set; } = "";
        public string Direccion { get; set; } = "";

        public string Tarifa { get; set; } = "";
        public string Sector { get; set; } = "";
    }
}