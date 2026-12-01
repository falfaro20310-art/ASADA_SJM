using System.ComponentModel.DataAnnotations;

namespace AsadaSJM.Models.ViewModels;

public class CrearAbonadoViewModel
{
    // =========================================================
    // DATOS DEL USUARIO
    // =========================================================

    [Required(ErrorMessage = "Los nombres son obligatorios.")]
    [StringLength(100)]
    public string Nombres { get; set; } = string.Empty;


    [Required(ErrorMessage = "El primer apellido es obligatorio.")]
    [StringLength(100)]
    public string PrimerApellido { get; set; } = string.Empty;


    [Required(ErrorMessage = "El segundo apellido es obligatorio.")]
    [StringLength(100)]
    public string SegundoApellido { get; set; } = string.Empty;


    [Required(ErrorMessage = "La identificación es obligatoria.")]
    [StringLength(20)]
    public string Identificacion { get; set; } = string.Empty;


    [Required(ErrorMessage = "El teléfono es obligatorio.")]
    [StringLength(20)]
    public string Telefono { get; set; } = string.Empty;


    [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [StringLength(200)]
    [EmailAddress(ErrorMessage = "Ingrese un correo electrónico válido.")]
    public string Correo { get; set; } = string.Empty;


    // =========================================================
    // DATOS DEL ABONADO
    // =========================================================

    [Required(ErrorMessage = "El NIS es obligatorio.")]
    [StringLength(30)]
    public string NIS { get; set; } = string.Empty;


    [Required(ErrorMessage = "El número de paja es obligatorio.")]
    [StringLength(30)]
    public string NumeroPaja { get; set; } = string.Empty;


    [StringLength(30)]
    public string? NumeroFinca { get; set; }


    [StringLength(30)]
    public string? NumeroPlano { get; set; }


    [Required(ErrorMessage = "La dirección es obligatoria.")]
    [StringLength(500)]
    public string Direccion { get; set; } = string.Empty;


    [Range(
        1,
        int.MaxValue,
        ErrorMessage = "Seleccione una tarifa.")]
    public int IdTarifa { get; set; }


    [Range(
        1,
        int.MaxValue,
        ErrorMessage = "Seleccione un sector.")]
    public int IdSector { get; set; }
}