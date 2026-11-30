using System.ComponentModel.DataAnnotations;

namespace AsadaSJM.Models.Pagos
{
    public class HistorialPagoDTO
    {
        [Key]
        public int IdPago { get; set; }
        public int IdRecibo { get; set; }
        public string Periodo { get; set; } = string.Empty;
        public string NIS { get; set; } = string.Empty;
        public DateTime FechaPago { get; set; }
        public decimal Monto { get; set; }
        public string Estado { get; set; } = string.Empty;
    }
}
