Namespace Folha

    ' Funcoes soltas da folha, no estilo antigo: um Module e a classe estatica do VB.
    Public Module FuncoesFolha

        Public Function ArredondarValor(valor As Decimal, Optional casas As Integer = 2) As Decimal
            Return Math.Round(valor, casas, MidpointRounding.AwayFromZero)
        End Function

        ' ByRef: o total de quem chama e alterado. Com limite, o total nao passa dele.
        Public Sub AcumularDesconto(ByRef total As Decimal, desconto As Decimal, Optional limite As Decimal = 0)
            total = total + desconto
            If limite > 0 And total > limite Then
                total = limite
            End If
        End Sub

        ' / sempre divide em Double e CInt arredonda meio para o par: 90 minutos dao 2 horas, 150 tambem.
        Public Function MinutosParaHoras(minutos As Integer) As Integer
            Return CInt(minutos / 60)
        End Function

        Public Function ContarDiasUteis(diasCorridos As Integer) As Integer
            Return (diasCorridos \ 7) * 5 + Math.Min(diasCorridos Mod 7, 5)
        End Function

        ' Soma so os valores acima do minimo. A Function(v) usa o minimo, entao vira uma classe _Closure$__.
        Public Function SomarAcimaDe(valores As Decimal(), minimo As Decimal) As Decimal
            Return valores.Where(Function(v) v > minimo).Sum()
        End Function

    End Module

End Namespace
