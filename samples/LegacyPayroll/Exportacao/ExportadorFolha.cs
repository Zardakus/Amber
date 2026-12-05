using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LegacyPayroll.Dominio;
using Microsoft.Data.SqlClient;

namespace LegacyPayroll.Exportacao
{
    public class ExportadorFolha
    {
        private string connectionString;

        public ExportadorFolha(string connectionString)
        {
            this.connectionString = connectionString;
        }

        public string MontarLinhaCsv(Funcionario funcionario)
        {
            CultureInfo cultura = CultureInfo.GetCultureInfo("pt-BR");
            return funcionario.Id + ";" + funcionario.Nome + ";" + funcionario.SalarioBase.ToString("N2", cultura);
        }

        public void ExportarCsv(IList<Funcionario> funcionarios, string caminho)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ID;NOME;SALARIO");
            foreach (Funcionario f in funcionarios)
            {
                sb.AppendLine(MontarLinhaCsv(f));
            }
            File.WriteAllText(caminho, sb.ToString());
        }

        public int ContarRegistrosExportados()
        {
            using (SqlConnection conexao = new SqlConnection(connectionString))
            {
                conexao.Open();
                SqlCommand comando = new SqlCommand("SELECT COUNT(*) FROM EXPORTACAO_FOLHA", conexao);
                return (int)comando.ExecuteScalar();
            }
        }
    }
}
