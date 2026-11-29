using System;
using LegacyPayroll.Dominio;

namespace LegacyPayroll.Ferias
{
    public class ServicoFerias
    {
        private IRepositorioFuncionario repositorio;

        public ServicoFerias(IRepositorioFuncionario repositorio)
        {
            this.repositorio = repositorio;
        }

        public int CalcularDiasDeDireito(PeriodoAquisitivo periodo)
        {
            if (periodo == null)
            {
                throw new ArgumentNullException("periodo");
            }

            int faltas = periodo.FaltasInjustificadas;
            if (faltas <= 5) return 30;
            if (faltas <= 14) return 24;
            if (faltas <= 23) return 18;
            if (faltas <= 32) return 12;
            return 0;
        }

        public decimal CalcularValorFerias(int funcionarioId, PeriodoAquisitivo periodo, int diasVendidos)
        {
            Funcionario funcionario = repositorio.ObterPorId(funcionarioId);
            if (funcionario == null)
            {
                throw new InvalidOperationException("Funcionario " + funcionarioId + " nao encontrado");
            }

            if (funcionario.Contrato != TipoContrato.Clt)
            {
                return 0;
            }

            int dias = CalcularDiasDeDireito(periodo);
            if (diasVendidos > dias / 3)
            {
                diasVendidos = dias / 3;
            }

            decimal valorDia = funcionario.SalarioBase / 30;
            decimal ferias = valorDia * (dias - diasVendidos);
            decimal terco = ferias / 3;
            decimal abono = valorDia * diasVendidos * 4 / 3;

            return Math.Round(ferias + terco + abono, 2);
        }
    }
}
