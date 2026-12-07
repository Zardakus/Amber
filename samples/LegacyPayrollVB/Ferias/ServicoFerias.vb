Imports LegacyPayrollVB.Dominio

Namespace Ferias

    Public Class ServicoFerias

        Private repositorio As IRepositorioFuncionario

        Public Sub New(repositorio As IRepositorioFuncionario)
            Me.repositorio = repositorio
        End Sub

        Public Function CalcularDiasDeDireito(periodo As PeriodoAquisitivo) As Integer
            If periodo Is Nothing Then
                Throw New ArgumentNullException("periodo")
            End If

            Dim faltas As Integer = periodo.FaltasInjustificadas
            If faltas <= 5 Then Return 30
            If faltas <= 14 Then Return 24
            If faltas <= 23 Then Return 18
            If faltas <= 32 Then Return 12
            Return 0
        End Function

        Public Function CalcularValorFerias(funcionarioId As Integer, periodo As PeriodoAquisitivo, diasVendidos As Integer) As Decimal
            Dim funcionario As Funcionario = repositorio.ObterPorId(funcionarioId)
            If funcionario Is Nothing Then
                Throw New InvalidOperationException("Funcionario " & funcionarioId & " nao encontrado")
            End If

            If funcionario.Contrato <> TipoContrato.Clt Then
                Return 0
            End If

            Dim dias As Integer = CalcularDiasDeDireito(periodo)
            ' \ divide inteiros como o / do C#; o / do VB sempre divide em Double.
            If diasVendidos > dias \ 3 Then
                diasVendidos = dias \ 3
            End If

            Dim valorDia As Decimal = funcionario.SalarioBase / 30
            Dim ferias As Decimal = valorDia * (dias - diasVendidos)
            Dim terco As Decimal = ferias / 3
            Dim abono As Decimal = valorDia * diasVendidos * 4 / 3

            Return Math.Round(ferias + terco + abono, 2)
        End Function

    End Class

End Namespace
