using System;

namespace LegacyPayroll.Ponto
{
    public class ControlePonto
    {
        public string RegistrarEntrada(int funcionarioId)
        {
            DateTime agora = DateTime.Now;
            return funcionarioId + ";" + agora.ToString("yyyy-MM-dd HH:mm:ss");
        }

        public bool EstaAtrasado(TimeSpan horarioPrevisto)
        {
            return DateTime.Now.TimeOfDay > horarioPrevisto.Add(TimeSpan.FromMinutes(10));
        }

        public bool EhDiaUtil()
        {
            DateTime hoje = ObterHoje();
            return hoje.DayOfWeek != DayOfWeek.Saturday && hoje.DayOfWeek != DayOfWeek.Sunday;
        }

        public decimal CalcularHorasExtras(TimeSpan entrada, TimeSpan saida, TimeSpan jornada)
        {
            if (saida < entrada)
            {
                // virada de dia
                saida = saida.Add(TimeSpan.FromHours(24));
            }

            TimeSpan trabalhado = saida - entrada;
            if (trabalhado <= jornada)
            {
                return 0;
            }

            return Math.Round((decimal)(trabalhado - jornada).TotalHours, 2);
        }

        private DateTime ObterHoje()
        {
            return DateTime.Today;
        }
    }
}
