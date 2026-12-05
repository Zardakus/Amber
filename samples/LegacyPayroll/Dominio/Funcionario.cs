using System;

namespace LegacyPayroll.Dominio
{
    public class Funcionario
    {
        public int Id { get; set; }
        public string Nome { get; set; }
        public string Cpf { get; set; }
        public decimal SalarioBase { get; set; }
        public DateTime DataAdmissao { get; set; }
        public int Dependentes { get; set; }
        public TipoContrato Contrato { get; set; }
        public bool Ativo { get; set; }
    }

    public enum TipoContrato
    {
        Clt = 1,
        Estagio = 2,
        Pj = 3
    }
}
