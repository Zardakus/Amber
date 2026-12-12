Namespace Dominio

    Public Interface IRepositorioFuncionario
        Function ObterPorId(id As Integer) As Funcionario
        Function ListarAtivos() As IList(Of Funcionario)
    End Interface

End Namespace
