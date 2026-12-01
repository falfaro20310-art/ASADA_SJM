namespace AsadaSJM.Models.ViewModels;

public class AbonadoListadoViewModel
{
    public int IdAbonado { get; set; }
    public int IdUsuario { get; set; }
    public string NombreCompleto { get; set; } = string.Empty;
    public string Identificacion { get; set; } = string.Empty;
    public string CorreoElectronico { get; set; } = string.Empty;
    public string NIS { get; set; } = string.Empty;
    public string NumeroPaja { get; set; } = string.Empty;
    public string? NumeroFinca { get; set; }
    public string? NumeroPlano { get; set; }
    public string Direccion { get; set; } = string.Empty;
    public int IdTarifa { get; set; }
    public string TarifaNombre { get; set; } = string.Empty;
    public int IdSector { get; set; }
    public string SectorNombre { get; set; } = string.Empty;
}
