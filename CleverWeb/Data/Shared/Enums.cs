namespace CleverWeb.Data.Shared
{
    public class Enums
    {
        public enum TipoContribuicao
        {
            Dízimo = 1,
            Oferta = 2,
            Missão = 3
        }
        public enum TipoRepeticaoDespesa
        {
            Única = 0,
            Parcelada = 1,
            Fixa = 2
        }

        public enum FormaPagto
        {
            Pix = 1,
            Dinheiro = 2,
        }
    }
}
