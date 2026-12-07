namespace AsadaSJM.Models;

public sealed class MisTramitesViewModel
{
    public string Filtro { get; set; } = "pendientes";
    public int TotalTramites { get; set; }
    public int TotalPendientes { get; set; }
    public int TotalFinalizados { get; set; }
    public List<TramiteAbonadoResumenViewModel> Tramites { get; set; } = new();
}

public sealed class TramiteAbonadoResumenViewModel
{
    public int IdTramite { get; set; }
    public string NumeroTramite { get; set; } = string.Empty;
    public string TipoTramite { get; set; } = string.Empty;
    public string NIS { get; set; } = string.Empty;
    public string NumeroPaja { get; set; } = string.Empty;
    public DateTime FechaSolicitud { get; set; }
    public string Estado { get; set; } = string.Empty;
    public DateTime? FechaFinalizacion { get; set; }
    public string Observaciones { get; set; } = string.Empty;
    public bool EsFinalizado { get; set; }
}

public sealed class DetalleTramiteAbonadoViewModel
{
    public int IdTramite { get; set; }
    public string NumeroTramite { get; set; } = string.Empty;
    public string TipoTramite { get; set; } = string.Empty;
    public string NIS { get; set; } = string.Empty;
    public string NumeroPaja { get; set; } = string.Empty;
    public DateTime FechaSolicitud { get; set; }
    public string Estado { get; set; } = string.Empty;
    public DateTime? FechaFinalizacion { get; set; }
    public string Observaciones { get; set; } = string.Empty;
    public string PropositoDisponibilidad { get; set; } = string.Empty;
    public string DescripcionProyecto { get; set; } = string.Empty;
    public List<SeguimientoTramiteAbonadoViewModel> Seguimiento { get; set; } = new();
    public List<DocumentoTramiteAbonadoViewModel> DocumentosFinales { get; set; } = new();
}

public sealed class SeguimientoTramiteAbonadoViewModel
{
    public int IdSeguimiento { get; set; }
    public string Comentario { get; set; } = string.Empty;
    public string EstadoAnterior { get; set; } = string.Empty;
    public string EstadoNuevo { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}

public sealed class DocumentoTramiteAbonadoViewModel
{
    public int IdDocumento { get; set; }
    public string NombreArchivo { get; set; } = string.Empty;
    public DateTime FechaCarga { get; set; }
}
