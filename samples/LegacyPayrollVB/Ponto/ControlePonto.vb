Namespace Ponto

    Public Class ControlePonto

        Public Function RegistrarEntrada(funcionarioId As Integer) As String
            Dim agora As Date = Now
            Return funcionarioId & ";" & agora.ToString("yyyy-MM-dd HH:mm:ss")
        End Function

        Public Function EstaAtrasado(horarioPrevisto As TimeSpan) As Boolean
            Return Now.TimeOfDay > horarioPrevisto.Add(TimeSpan.FromMinutes(10))
        End Function

        Public Function EhDiaUtil() As Boolean
            Dim hoje As Date = ObterHoje()
            Return hoje.DayOfWeek <> DayOfWeek.Saturday And hoje.DayOfWeek <> DayOfWeek.Sunday
        End Function

        Public Function CalcularHorasExtras(entrada As TimeSpan, saida As TimeSpan, jornada As TimeSpan) As Decimal
            If saida < entrada Then
                ' virada de dia
                saida = saida.Add(TimeSpan.FromHours(24))
            End If

            Dim trabalhado As TimeSpan = saida - entrada
            If trabalhado <= jornada Then
                Return 0
            End If

            Return Math.Round(CDec((trabalhado - jornada).TotalHours), 2)
        End Function

        Private Function ObterHoje() As Date
            Return Today
        End Function

    End Class

End Namespace
