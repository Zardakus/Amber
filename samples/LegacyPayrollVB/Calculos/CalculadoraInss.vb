Namespace Calculos

    ' Tabela progressiva FICTICIA, apenas para demonstracao. Nao usar em folha real.
    Public Class CalculadoraInss

        Public Function CalcularContribuicao(salarioBruto As Decimal) As Decimal
            If salarioBruto <= 0 Then
                Return 0
            End If

            Dim contribuicao As Decimal = 0
            Dim restante As Decimal = salarioBruto

            If salarioBruto > 7800D Then
                restante = 7800D
            End If

            If restante > 4200D Then
                contribuicao += (restante - 4200D) * 0.14D
                restante = 4200D
            End If
            If restante > 2800D Then
                contribuicao += (restante - 2800D) * 0.12D
                restante = 2800D
            End If
            If restante > 1500D Then
                contribuicao += (restante - 1500D) * 0.09D
                restante = 1500D
            End If
            contribuicao += restante * 0.075D

            Return Math.Round(contribuicao, 2, MidpointRounding.AwayFromZero)
        End Function

        Public Function CalcularAliquotaEfetiva(salarioBruto As Decimal) As Decimal
            If salarioBruto <= 0 Then
                Return 0
            End If

            Dim contribuicao As Decimal = CalcularContribuicao(salarioBruto)
            Return Math.Round(contribuicao / salarioBruto * 100, 2)
        End Function

        ' Valor inteiro para o recibo antigo. CInt arredonda meio para o par: 82,50 vira 82, 83,50 vira 84.
        Public Function CalcularContribuicaoInteira(salarioBruto As Decimal) As Integer
            Return CInt(CalcularContribuicao(salarioBruto))
        End Function

    End Class

End Namespace
