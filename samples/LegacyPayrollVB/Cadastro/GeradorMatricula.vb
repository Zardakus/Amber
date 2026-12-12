Imports LegacyPayrollVB.Dominio

Namespace Cadastro

    Public Class GeradorMatricula

        ' String.GetHashCode() muda a cada execucao do processo no .NET moderno.
        ' Nenhuma regra estatica pega isso: e o caso de quarentena (nao determinismo em tempo de execucao).
        Public Function GerarMatricula(funcionario As Funcionario) As String
            Dim sufixo As Integer = Math.Abs(funcionario.Nome.GetHashCode()) Mod 100000
            Return funcionario.DataAdmissao.Year & "-" & sufixo.ToString("D5")
        End Function

        Public Function GerarSenhaProvisoria() As String
            Randomize()
            Return "Tmp" & CInt(Int(Rnd() * 9000) + 1000)
        End Function

        Public Function GerarProtocolo() As String
            Return "PRT-" & Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper()
        End Function

    End Class

End Namespace
