namespace AsadaSJM.Models.ViewModels;

public sealed class GestionTramitesViewModel
{
    public string Busqueda { get; set; } = string.Empty;
    public string Filtro { get; set; } = "Todos";
    public int Total { get; set; }
    public int Pendientes { get; set; }
    public int Finalizados { get; set; }
    public List<GestionTramiteFilaViewModel> Tramites { get; set; } = new();
}

public sealed class GestionTramiteFilaViewModel
{
    public int IdTramite { get; set; }
    public string NumeroTramite { get; set; } = string.Empty;
    public string TipoTramite { get; set; } = string.Empty;
    public string Solicitante { get; set; } = string.Empty;
    public string Identificacion { get; set; } = string.Empty;
    public string NumeroPaja { get; set; } = string.Empty;
    public string NIS { get; set; } = string.Empty;
    public DateTime FechaSolicitud { get; set; }
    public DateTime? FechaFinalizacion { get; set; }
    public string Estado { get; set; } = string.Empty;
    public string Observaciones { get; set; } = string.Empty;
    public bool EsDisponibilidad { get; set; }
    public bool TieneConstancia { get; set; }
    public bool EsFinalizado => FechaFinalizacion.HasValue || Estado.Trim().ToUpperInvariant() is "APROBADO" or "RECHAZADO" or "FINALIZADO" or "CERRADO" or "CANCELADO" or "RESUELTO";
}

public sealed class GestionTramiteDetalleViewModel
{
    public GestionTramiteFilaViewModel Tramite { get; set; } = new();
    public List<GestionTramiteMovimientoViewModel> Seguimiento { get; set; } = new();
}

public sealed class GestionTramiteMovimientoViewModel
{
    public DateTime Fecha { get; set; }
    public string Responsable { get; set; } = string.Empty;
    public string Comentario { get; set; } = string.Empty;
    public string EstadoAnterior { get; set; } = string.Empty;
    public string EstadoNuevo { get; set; } = string.Empty;
}
