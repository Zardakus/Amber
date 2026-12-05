using System;

namespace LegacyPayroll.Calculos
{
    // Tabela progressiva FICTICIA, apenas para demonstracao. Nao usar em folha real.
    public class CalculadoraInss
    {
        public decimal CalcularContribuicao(decimal salarioBruto)
        {
            if (salarioBruto <= 0)
            {
                return 0;
            }

            decimal contribuicao = 0;
            decimal restante = salarioBruto;

            if (salarioBruto > 7800m)
            {
                restante = 7800m;
            }

            if (restante > 4200m)
            {
                contribuicao += (restante - 4200m) * 0.14m;
                restante = 4200m;
            }
            if (restante > 2800m)
            {
                contribuicao += (restante - 2800m) * 0.12m;
                restante = 2800m;
            }
            if (restante > 1500m)
            {
                contribuicao += (restante - 1500m) * 0.09m;
                restante = 1500m;
            }
            contribuicao += restante * 0.075m;

            return Math.Round(contribuicao, 2, MidpointRounding.AwayFromZero);
        }

        public decimal CalcularAliquotaEfetiva(decimal salarioBruto)
        {
            if (salarioBruto <= 0)
            {
                return 0;
            }

            decimal contribuicao = CalcularContribuicao(salarioBruto);
            return Math.Round(contribuicao / salarioBruto * 100, 2);
        }
    }
}
