using AutoMapper;
using CleverWeb.Features.Despesa.ViewModels;

namespace CleverWeb.Features.Despesa.Mapping
{
    public class DespesaProfile : Profile
    {
        public DespesaProfile()
        {
            CreateMap<Models.Despesa, DespesaViewModel>()
                .ForMember(vm => vm.Paga, conf => conf.MapFrom(d => d.DataPagamento.HasValue))
                .ForMember(vm => vm.Prevista, conf => conf.Ignore());
        }
    }
}
