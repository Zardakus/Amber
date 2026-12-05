using System;
using LegacyPayroll.Dominio;

namespace LegacyPayroll.Cadastro
{
    public class GeradorMatricula
    {
        // string.GetHashCode() muda a cada execucao do processo no .NET moderno.
        // Nenhuma regra estatica pega isso: e o caso de quarentena (nao determinismo em tempo de execucao).
        public string GerarMatricula(Funcionario funcionario)
        {
            int sufixo = Math.Abs(funcionario.Nome.GetHashCode()) % 100000;
            return funcionario.DataAdmissao.Year + "-" + sufixo.ToString("D5");
        }

        public string GerarSenhaProvisoria()
        {
            Random random = new Random();
            return "Tmp" + random.Next(1000, 9999);
        }

        public string GerarProtocolo()
        {
            return "PRT-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper();
        }
    }
}
