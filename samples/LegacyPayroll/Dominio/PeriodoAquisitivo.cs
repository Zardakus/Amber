using System;

namespace LegacyPayroll.Dominio
{
    public class PeriodoAquisitivo
    {
        public PeriodoAquisitivo(DateTime inicio, DateTime fim)
        {
            Inicio = inicio;
            Fim = fim;
        }

        public DateTime Inicio { get; private set; }
        public DateTime Fim { get; private set; }
        public int FaltasInjustificadas { get; set; }
    }
}
