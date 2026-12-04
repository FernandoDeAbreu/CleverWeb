using CleverWeb.Features.Despesa.ViewModels;
using FluentValidation;
using static CleverWeb.Data.Shared.Enums;

namespace CleverWeb.Features.Despesa.Validators
{
    public class DespesaValidator : AbstractValidator<DespesaViewModel>
    {
        public DespesaValidator()
        {
            RuleFor(x => x.Descricao)
                .NotEmpty().WithMessage("Informe a descrição.")
                .MaximumLength(35);
            RuleFor(x => x.FornecedorId).GreaterThan(0).WithMessage("Selecione um fornecedor.");
            RuleFor(x => x.CaixaSaida).IsInEnum();
            RuleFor(x => x.TipoRepeticao).IsInEnum();
            RuleFor(x => x.Valor).PrecisionScale(8, 2, true).WithMessage("Informe um valor com até duas casas decimais.");
            RuleFor(x => x.QuantidadeParcelas)
                .NotNull().GreaterThan(1).WithMessage("Informe pelo menos duas parcelas.")
                .When(x => x.Id == 0 && x.TipoRepeticao == TipoRepeticaoDespesa.Parcelada);
            RuleFor(x => x.DataPagamento)
                .LessThanOrEqualTo(_ => DateTime.Today).WithMessage("A data do pagamento deve ser hoje ou anterior.")
                .When(x => x.Paga && x.DataPagamento.HasValue);
   
        }
    }
}
