using System;

namespace LegacyPayroll.Calculos
{
    // Faixas e deducoes FICTICIAS, apenas para demonstracao.
    public class CalculadoraIrrf
    {
        public decimal CalcularImposto(decimal salarioBruto, decimal descontoInss, int dependentes)
        {
            decimal baseCalculo = salarioBruto - descontoInss - (dependentes * 190m);

            if (baseCalculo <= 2300m)
            {
                return 0;
            }

            decimal imposto;
            if (baseCalculo <= 2800m)
            {
                imposto = baseCalculo * 0.075m - 172.50m;
            }
            else
            {
                if (baseCalculo <= 3700m)
                {
                    imposto = baseCalculo * 0.15m - 382.50m;
                }
                else
                {
                    if (baseCalculo <= 4600m)
                    {
                        imposto = baseCalculo * 0.225m - 660m;
                    }
                    else
                    {
                        imposto = baseCalculo * 0.275m - 890m;
                    }
                }
            }

            if (imposto < 10m)
            {
                // imposto abaixo de 10 reais nao e retido
                return 0;
            }

            return Math.Round(imposto, 2);
        }

        public string DescreverFaixa(decimal baseCalculo)
        {
            if (baseCalculo <= 2300m) return "ISENTO";
            if (baseCalculo <= 2800m) return "FAIXA 1";
            if (baseCalculo <= 3700m) return "FAIXA 2";
            if (baseCalculo <= 4600m) return "FAIXA 3";
            return "FAIXA 4";
        }
    }
}
