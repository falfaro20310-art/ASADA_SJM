namespace AsadaSJM.Models.ViewModels;

public sealed class GestionDocumentosViewModel
{
    public string Busqueda { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Filtro { get; set; } = "Todos";
    public List<string> Tipos { get; set; } = new();
    public List<GestionDocumentoFilaViewModel> Documentos { get; set; } = new();
    public int Total { get; set; }
    public int Vigentes { get; set; }
    public int PorVencer { get; set; }
    public int Vencidos { get; set; }
    public int SinVigencia { get; set; }
}

public sealed class GestionDocumentoFilaViewModel
{
    public int IdDocumento { get; set; }
    public int IdTramite { get; set; }
    public string NumeroTramite { get; set; } = string.Empty;
    public string TipoTramite { get; set; } = string.Empty;
    public string Solicitante { get; set; } = string.Empty;
    public string Identificacion { get; set; } = string.Empty;
    public string NombreArchivo { get; set; } = string.Empty;
    public string TipoDocumento { get; set; } = string.Empty;
    public DateTime FechaCarga { get; set; }
    public DateTime? FechaEmision { get; set; }
    public int? VigenciaDias { get; set; }
    public DateTime? FechaVencimiento
    {
        get
        {
            if (FechaEmision is not DateTime fecha || VigenciaDias is not int dias || dias < 0)
                return null;
            // Evita que un valor histórico inválido impida consultar el listado.
            if (dias > (DateTime.MaxValue.Date - fecha.Date).TotalDays) return null;
            return fecha.Date.AddDays(dias);
        }
    }
    public string EstadoVigencia(DateTime hoy)
    {
        if (FechaVencimiento is not DateTime vence) return "SinVigencia";
        if (vence < hoy.Date) return "Vencidos";
        if ((vence - hoy.Date).TotalDays <= 7) return "PorVencer";
        return "Vigentes";
    }
}
