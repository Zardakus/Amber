Namespace Dominio

    Public Class PeriodoAquisitivo

        Public Sub New(inicio As Date, fim As Date)
            Me.Inicio = inicio
            Me.Fim = fim
        End Sub

        Public Property Inicio As Date
        Public Property Fim As Date
        Public Property FaltasInjustificadas As Integer

    End Class

End Namespace
