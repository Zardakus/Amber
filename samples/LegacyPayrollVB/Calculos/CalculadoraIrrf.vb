Namespace Calculos

    ' Faixas e deducoes FICTICIAS, apenas para demonstracao.
    Public Class CalculadoraIrrf

        Public Function CalcularImposto(salarioBruto As Decimal, descontoInss As Decimal, dependentes As Integer) As Decimal
            Dim baseCalculo As Decimal = salarioBruto - descontoInss - (dependentes * 190D)

            If baseCalculo <= 2300D Then
                Return 0
            End If

            Dim imposto As Decimal
            If baseCalculo <= 2800D Then
                imposto = baseCalculo * 0.075D - 172.5D
            Else
                If baseCalculo <= 3700D Then
                    imposto = baseCalculo * 0.15D - 382.5D
                Else
                    If baseCalculo <= 4600D Then
                        imposto = baseCalculo * 0.225D - 660D
                    Else
                        imposto = baseCalculo * 0.275D - 890D
                    End If
                End If
            End If

            If imposto < 10D Then
                ' imposto abaixo de 10 reais nao e retido
                Return 0
            End If

            Return Math.Round(imposto, 2)
        End Function

        Public Function DescreverFaixa(baseCalculo As Decimal) As String
            If baseCalculo <= 2300D Then Return "ISENTO"
            If baseCalculo <= 2800D Then Return "FAIXA 1"
            If baseCalculo <= 3700D Then Return "FAIXA 2"
            If baseCalculo <= 4600D Then Return "FAIXA 3"
            Return "FAIXA 4"
        End Function

        ' Parcelamento do imposto em centavos: \ e a divisao inteira, Mod e o resto.
        Public Function DividirEmParcelas(totalCentavos As Integer, parcelas As Integer) As String
            Dim valorParcela As Integer = totalCentavos \ parcelas
            Dim resto As Integer = totalCentavos Mod parcelas
            Return parcelas & " x " & valorParcela & " + " & resto
        End Function

    End Class

End Namespace
