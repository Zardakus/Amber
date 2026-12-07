Namespace Validacao

    ' Usa as funcoes de texto do VB (Len, Mid, Val), que contam a partir de 1.
    Public Class ValidadorCpf

        Public Shared Function RemoverMascara(cpf As String) As String
            If cpf Is Nothing Then
                Throw New ArgumentNullException("cpf")
            End If
            Return cpf.Replace(".", "").Replace("-", "").Trim()
        End Function

        Public Shared Function EhValido(cpf As String) As Boolean
            If cpf Is Nothing Then Return False

            Dim numeros As String = RemoverMascara(cpf)
            If Len(numeros) <> 11 Then Return False

            Dim todosIguais As Boolean = True
            For i As Integer = 2 To 11
                If Mid(numeros, i, 1) <> Mid(numeros, 1, 1) Then todosIguais = False
            Next
            If todosIguais Then Return False

            Dim soma As Integer = 0
            For i As Integer = 1 To 9
                soma = soma + Val(Mid(numeros, i, 1)) * (11 - i)
            Next
            Dim digito1 As Integer = If(soma Mod 11 < 2, 0, 11 - soma Mod 11)
            If Val(Mid(numeros, 10, 1)) <> digito1 Then Return False

            soma = 0
            For i As Integer = 1 To 10
                soma = soma + Val(Mid(numeros, i, 1)) * (12 - i)
            Next
            Dim digito2 As Integer = If(soma Mod 11 < 2, 0, 11 - soma Mod 11)
            Return Val(Mid(numeros, 11, 1)) = digito2
        End Function

        Public Shared Function Formatar(cpf As String) As String
            Dim numeros As String = RemoverMascara(cpf)
            If Len(numeros) <> 11 Then
                Throw New ArgumentException("CPF deve ter 11 digitos", "cpf")
            End If
            Return Mid(numeros, 1, 3) & "." & Mid(numeros, 4, 3) & "." & Mid(numeros, 7, 3) & "-" & Mid(numeros, 10, 2)
        End Function

    End Class

End Namespace
