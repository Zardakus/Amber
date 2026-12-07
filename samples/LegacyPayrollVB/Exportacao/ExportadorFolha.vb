Imports System.Globalization
Imports LegacyPayrollVB.Dominio
Imports Microsoft.Data.SqlClient

Namespace Exportacao

    Public Class ExportadorFolha

        Private connectionString As String

        Public Sub New(connectionString As String)
            Me.connectionString = connectionString
        End Sub

        Public Function MontarLinhaCsv(funcionario As Funcionario) As String
            Dim cultura As CultureInfo = CultureInfo.GetCultureInfo("pt-BR")
            Return funcionario.Id & ";" & funcionario.Nome & ";" & funcionario.SalarioBase.ToString("N2", cultura)
        End Function

        Public Sub ExportarCsv(funcionarios As IList(Of Funcionario), caminho As String)
            Dim arquivo As Integer = FreeFile()
            FileOpen(arquivo, caminho, OpenMode.Output)
            PrintLine(arquivo, "ID;NOME;SALARIO")
            For Each f As Funcionario In funcionarios
                PrintLine(arquivo, MontarLinhaCsv(f))
            Next
            FileClose(arquivo)
        End Sub

        Public Function ContarRegistrosExportados() As Integer
            Using conexao As New SqlConnection(connectionString)
                conexao.Open()
                Dim comando As New SqlCommand("SELECT COUNT(*) FROM EXPORTACAO_FOLHA", conexao)
                Return CInt(comando.ExecuteScalar())
            End Using
        End Function

    End Class

End Namespace
