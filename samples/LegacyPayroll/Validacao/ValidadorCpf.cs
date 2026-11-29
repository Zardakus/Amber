using System;

namespace LegacyPayroll.Validacao
{
    public static class ValidadorCpf
    {
        public static string RemoverMascara(string cpf)
        {
            if (cpf == null)
            {
                throw new ArgumentNullException("cpf");
            }
            return cpf.Replace(".", "").Replace("-", "").Trim();
        }

        public static bool EhValido(string cpf)
        {
            if (cpf == null) return false;

            string numeros = RemoverMascara(cpf);
            if (numeros.Length != 11) return false;

            bool todosIguais = true;
            for (int i = 1; i < 11; i++)
            {
                if (numeros[i] != numeros[0]) todosIguais = false;
            }
            if (todosIguais) return false;

            int soma = 0;
            for (int i = 0; i < 9; i++)
            {
                soma += (numeros[i] - '0') * (10 - i);
            }
            int digito1 = soma % 11 < 2 ? 0 : 11 - soma % 11;
            if (numeros[9] - '0' != digito1) return false;

            soma = 0;
            for (int i = 0; i < 10; i++)
            {
                soma += (numeros[i] - '0') * (11 - i);
            }
            int digito2 = soma % 11 < 2 ? 0 : 11 - soma % 11;
            return numeros[10] - '0' == digito2;
        }

        public static string Formatar(string cpf)
        {
            string numeros = RemoverMascara(cpf);
            if (numeros.Length != 11)
            {
                throw new ArgumentException("CPF deve ter 11 digitos", "cpf");
            }
            return numeros.Substring(0, 3) + "." + numeros.Substring(3, 3) + "." + numeros.Substring(6, 3) + "-" + numeros.Substring(9, 2);
        }
    }
}
