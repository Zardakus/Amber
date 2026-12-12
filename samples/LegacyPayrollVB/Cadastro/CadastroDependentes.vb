Namespace Cadastro

    Public Class CadastroDependentes

        Private nomes As New List(Of String)
        Private idades As New List(Of Integer)

        Public Sub Adicionar(nome As String, idade As Integer)
            nomes.Add(nome)
            idades.Add(idade)
        End Sub

        ' Propriedade padrao: cadastro(0) devolve o nome do primeiro dependente.
        Default Public ReadOnly Property Item(indice As Integer) As String
            Get
                Return nomes(indice)
            End Get
        End Property

        ' Propriedade com parametro: o C# nao a enxerga como propriedade, so como get_Idade/set_Idade.
        Public Property Idade(indice As Integer) As Integer
            Get
                Return idades(indice)
            End Get
            Set(value As Integer)
                idades(indice) = value
            End Set
        End Property

        Public Function Quantidade() As Integer
            Return nomes.Count
        End Function

        Public Function ContarMenoresDe(idadeLimite As Integer) As Integer
            Dim total As Integer = 0
            For i As Integer = 0 To idades.Count - 1
                If idades(i) < idadeLimite Then
                    total += 1
                End If
            Next
            Return total
        End Function

        ' Recebe Object: com Option Strict Off, documento.Length so e resolvido em tempo de execucao.
        Public Function TamanhoDoDocumento(documento As Object) As Integer
            If documento Is Nothing Then Return 0
            Return documento.Length
        End Function

    End Class

End Namespace
