Imports System.Reflection
Imports System.Reflection.Emit
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 非同期メソッドの例外フィルター（<c>Catch ... When</c>）が、Await の前に入れたローカル変数を読んでいないこと（07 §1 の 333）。
''' Release のビルドは、Await をまたいで使う変数だけを状態機械のフィールドに残し、フィルターでだけ読む変数は IL のローカルのままにするので、
''' 再開した後のフィルターでは空（既定値）になる。Debug のビルドはすべての変数を残すので、Debug のテストでは気づけない（release.ps1 の Release のテストで見つかる）。
''' </summary>
<TestClass>
Public Class AsyncFilterTests

    ''' <summary>
    ''' 本体・Core・更新用の exe の VB の状態機械（<c>VB$StateMachine_*</c> の MoveNext）の例外フィルターが、フィルターの中で入れていない IL のローカルを
    ''' 読まない（読むのは、状態機械のフィールドと、フィルターの中で入れた例外の変数だけ）。直すときは、フィルターでは例外だけを見て、ほかの判断は
    ''' End Try の後に移す（UpdateFolderClient.CopyOutAsync と同じ）。
    ''' </summary>
    <TestMethod>
    Public Sub FiltersInAsyncMethodsReadNoUnhoistedLocals()
        Dim found As New List(Of String)()
        Dim filters As New Dictionary(Of String, Integer)()
        Dim examined As New List(Of String)()
        Dim unreadable As New List(Of String)()
        For Each target As Assembly In {GetType(Global.MarkdownExplorer.UpdateFolderClient).Assembly, GetType(Global.MarkdownExplorer.Core.Update.UpdateCheck).Assembly, GetType(Global.MarkdownExplorer.Updater.UpdaterArguments).Assembly}
            Dim name As String = target.GetName().Name
            filters(name) = 0
            For Each machine As Type In TypesOf(target).Where(Function(item) item.Name.StartsWith("VB$StateMachine", StringComparison.Ordinal))
                Dim moveNext As MethodInfo = machine.GetMethod("MoveNext", BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
                Dim body As MethodBody = BodyOf(moveNext)
                If body Is Nothing Then
                    unreadable.Add(machine.FullName)
                    Continue For
                End If
                examined.Add(machine.FullName)
                Dim il As Byte() = body.GetILAsByteArray()
                For Each clause As ExceptionHandlingClause In body.ExceptionHandlingClauses
                    If clause.Flags <> ExceptionHandlingClauseOptions.Filter Then Continue For
                    filters(name) += 1
                    Dim reads As List(Of Integer) = UnassignedReads(il, clause.FilterOffset, clause.HandlerOffset)
                    If reads.Count > 0 Then found.Add(String.Format("{0} の IL_{1:X4} のフィルターが読むローカル {2}", machine.FullName, clause.FilterOffset, String.Join(", ", reads)))
                Next
            Next
        Next
        ' 見張りが働いていること（本体と Core の状態機械を読めて、フィルターがある。07 §1 の 333 で直した CopyOutAsync を読めた）。更新用の exe には非同期の処理がない
        Assert.IsTrue(filters("MarkdownExplorer") > 0 AndAlso filters("MarkdownExplorer.Core") > 0,
                      "状態機械の例外フィルターを調べられなかった（読めなかった状態機械: " & String.Join(", ", unreadable) & "）")
        Assert.IsTrue(examined.Any(Function(item) item.EndsWith("_CopyOutAsync", StringComparison.Ordinal) AndAlso item.Contains("UpdateFolderClient")),
                      "UpdateFolderClient.CopyOutAsync の状態機械を調べられなかった（読めなかった状態機械: " & String.Join(", ", unreadable) & "）")
        Assert.AreEqual(0, found.Count, "例外フィルターが、状態機械に残らないローカル変数を読んでいる: " & String.Join(" / ", found))
    End Sub

    Private Shared Function TypesOf(target As Assembly) As IEnumerable(Of Type)
        Try
            Return target.GetTypes()
        Catch ex As ReflectionTypeLoadException
            Return ex.Types.Where(Function(item) item IsNot Nothing)
        End Try
    End Function

    ''' <summary>メソッドの本体。読めない（ローカルの型を読み込めないなど）ときは Nothing。</summary>
    Private Shared Function BodyOf(method As MethodInfo) As MethodBody
        If method Is Nothing Then Return Nothing
        Try
            Return method.GetMethodBody()
        Catch ex As Exception When TypeOf ex Is TypeLoadException OrElse TypeOf ex Is IO.FileNotFoundException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is BadImageFormatException
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' IL の start から stopAt の手前までで、その中で入れる（stloc）より前に読む（ldloc・ldloca）ローカルの番号。分岐は追わず、先頭から順に読む近似
    ''' （VB のフィルターは、先頭で例外を入れてから条件を調べる短い形なので足りる）。
    ''' </summary>
    Private Shared Function UnassignedReads(il As Byte(), start As Integer, stopAt As Integer) As List(Of Integer)
        Dim written As New HashSet(Of Integer)()
        Dim reads As New List(Of Integer)()
        Dim position As Integer = start
        While position < stopAt
            Dim code As OpCode
            Dim operand As Integer
            If il(position) = &HFE Then
                code = TwoByteCodes(il(position + 1))
                operand = position + 2
            Else
                code = OneByteCodes(il(position))
                operand = position + 1
            End If
            Dim index As Integer = LocalIndex(code, il, operand)
            If index >= 0 Then
                If code.Name.StartsWith("st", StringComparison.Ordinal) Then
                    written.Add(index)
                ElseIf Not written.Contains(index) AndAlso Not reads.Contains(index) Then
                    reads.Add(index)
                End If
            End If
            position = operand + OperandSize(code, il, operand)
        End While
        Return reads
    End Function

    Private Shared Function LocalIndex(code As OpCode, il As Byte(), operand As Integer) As Integer
        Select Case code.Name
            Case "ldloc.0", "stloc.0" : Return 0
            Case "ldloc.1", "stloc.1" : Return 1
            Case "ldloc.2", "stloc.2" : Return 2
            Case "ldloc.3", "stloc.3" : Return 3
            Case "ldloc.s", "ldloca.s", "stloc.s" : Return il(operand)
            Case "ldloc", "ldloca", "stloc" : Return BitConverter.ToUInt16(il, operand)
            Case Else : Return -1
        End Select
    End Function

    Private Shared Function OperandSize(code As OpCode, il As Byte(), operand As Integer) As Integer
        Select Case code.OperandType
            Case OperandType.InlineNone : Return 0
            Case OperandType.ShortInlineBrTarget, OperandType.ShortInlineI, OperandType.ShortInlineVar : Return 1
            Case OperandType.InlineVar : Return 2
            Case OperandType.InlineI8, OperandType.InlineR : Return 8
            Case OperandType.InlineSwitch : Return 4 + 4 * BitConverter.ToInt32(il, operand)
            Case Else : Return 4
        End Select
    End Function

    Private Shared ReadOnly OneByteCodes As Dictionary(Of Integer, OpCode) = CodesOfSize(1)
    Private Shared ReadOnly TwoByteCodes As Dictionary(Of Integer, OpCode) = CodesOfSize(2)

    ''' <summary>大きさ（1 か 2 バイト）ごとの命令の表（キーは最後のバイト）。</summary>
    Private Shared Function CodesOfSize(size As Integer) As Dictionary(Of Integer, OpCode)
        Dim codes As New Dictionary(Of Integer, OpCode)()
        For Each field As FieldInfo In GetType(OpCodes).GetFields(BindingFlags.Public Or BindingFlags.Static)
            Dim code As OpCode = DirectCast(field.GetValue(Nothing), OpCode)
            If code.Size = size Then codes(code.Value And &HFF) = code
        Next
        Return codes
    End Function

End Class
