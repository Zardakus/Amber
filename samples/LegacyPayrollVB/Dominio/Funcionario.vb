Namespace Dominio

    Public Class Funcionario
        Public Property Id As Integer
        Public Property Nome As String
        Public Property Cpf As String
        Public Property SalarioBase As Decimal
        Public Property DataAdmissao As Date
        Public Property Dependentes As Integer
        Public Property Contrato As TipoContrato
        Public Property Ativo As Boolean
    End Class

    Public Enum TipoContrato
        Clt = 1
        Estagio = 2
        Pj = 3
    End Enum

End Namespace
