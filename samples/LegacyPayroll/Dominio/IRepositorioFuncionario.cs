using System.Collections.Generic;

namespace LegacyPayroll.Dominio
{
    public interface IRepositorioFuncionario
    {
        Funcionario ObterPorId(int id);
        IList<Funcionario> ListarAtivos();
    }
}
