using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Models;

public class RecorrenciaDespesa
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public string Descricao { get; set; } = string.Empty;
    public decimal Valor { get; set; }
    public TipoContribuicao CaixaSaida { get; set; }
    public int FornecedorId { get; set; }
    public Fornecedor? Fornecedor { get; set; }
    public int DiaVencimento { get; set; }
    public DateTime? ProximoVencimento { get; set; }
}
