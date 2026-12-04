using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Despesa.ViewModels;

public class RecorrenciaDespesaViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Informe a descrição.")]
    [StringLength(35)]
    [Display(Name = "Descrição")]
    public string Descricao { get; set; } = string.Empty;

    [Range(0.01, 999999.99, ErrorMessage = "Informe um valor válido em reais.")]
    public decimal Valor { get; set; }

    [EnumDataType(typeof(TipoContribuicao))]
    [Display(Name = "Saída do caixa")]
    public TipoContribuicao CaixaSaida { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Selecione um fornecedor.")]
    [Display(Name = "Fornecedor")]
    public int FornecedorId { get; set; }

    [Range(1, 31, ErrorMessage = "Informe um dia entre 1 e 31.")]
    [Display(Name = "Dia do vencimento")]
    public int DiaVencimento { get; set; }

    public DateTime? ProximoVencimento { get; set; }
    public IEnumerable<SelectListItem>? FornecedorList { get; set; }
}
