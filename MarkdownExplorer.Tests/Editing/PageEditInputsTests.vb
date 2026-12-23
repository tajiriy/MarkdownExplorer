Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Editing
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ページが出している入力欄・直しているものと、頼んだ入力欄の状態（04 §7.4。M4-363b）。</summary>
<TestClass>
Public Class PageEditInputsTests

    Private Const Token As String = "abcd0123"

    Private Shared Function SourceCommit(block As Integer, Optional insert As String = Nothing) As PageEditSource
        Dim extra As String = If(insert Is Nothing, "", ",""insert"":" & insert)
        Return PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""" & Token & """,""block"":" & block & ",""text"":""x""" & extra & "}")
    End Function

    Private Shared Function Filled() As PageEditInputs
        Dim inputs As New PageEditInputs()
        inputs.ApplyState(PageEditStateKind.Source, -1)
        inputs.Insert = PageEditInsert.ForParagraph(Token, 1, 2, False)
        inputs.Markdown = New MarkdownInsertRequest(Token, 2, True)
        inputs.Diagram = New DiagramEditRequest(Token, 3)
        inputs.Source = New SourceEditRequest(Token, 4)
        Return inputs
    End Function

    ''' <summary>初めは、何も直しておらず、頼んだ入力欄もない。</summary>
    <TestMethod>
    Public Sub StartsEmpty()
        Dim inputs As New PageEditInputs()
        Assert.AreEqual(PageEditStateKind.None, inputs.Kind)
        Assert.AreEqual(-1, inputs.EditingRun)
        Assert.IsNull(inputs.Insert)
        Assert.IsNull(inputs.Markdown)
        Assert.IsNull(inputs.Diagram)
        Assert.IsNull(inputs.Source)
    End Sub

    ''' <summary>初期化（編集を始める・終える・描き直す・ページを読み直す）は、直しているものと頼んだ入力欄をすべて消す。</summary>
    <TestMethod>
    Public Sub ResetClearsEverything()
        Dim inputs As PageEditInputs = Filled()
        inputs.EditingRun = 5
        inputs.Reset()
        Assert.AreEqual(PageEditStateKind.None, inputs.Kind)
        Assert.AreEqual(-1, inputs.EditingRun)
        Assert.IsNull(inputs.Insert)
        Assert.IsNull(inputs.Markdown)
        Assert.IsNull(inputs.Diagram)
        Assert.IsNull(inputs.Source)
    End Sub

    ''' <summary>ランの文字を直し始めたら、そのランを覚える。直しているものを替えたら、前のものを返す。</summary>
    <TestMethod>
    Public Sub StateChangesReturnPreviousAndKeepRunOnlyForRun()
        Dim inputs As New PageEditInputs()
        Assert.AreEqual(PageEditStateKind.None, inputs.ApplyState(PageEditStateKind.Run, 7))
        Assert.AreEqual(PageEditStateKind.Run, inputs.Kind)
        Assert.AreEqual(7, inputs.EditingRun)
        Assert.AreEqual(PageEditStateKind.Run, inputs.ApplyState(PageEditStateKind.Source, 7))
        Assert.AreEqual(-1, inputs.EditingRun)
        Assert.AreEqual(PageEditStateKind.Source, inputs.Kind)
    End Sub

    ''' <summary>ソースの入力欄を閉じた（前がソース、今はなし）ときだけ、頼んだ入力欄を消す。ランの文字に替わったときは消さない。</summary>
    <TestMethod>
    Public Sub ClosingSourceInputClearsRequestsOnly()
        Dim inputs As PageEditInputs = Filled()
        inputs.ApplyState(PageEditStateKind.Run, 2)
        Assert.IsNotNull(inputs.Insert)
        Assert.IsNotNull(inputs.Source)
        inputs.ApplyState(PageEditStateKind.Source, -1)
        Assert.AreEqual(PageEditStateKind.Source, inputs.ApplyState(PageEditStateKind.None, 2))
        Assert.IsNull(inputs.Insert)
        Assert.IsNull(inputs.Markdown)
        Assert.IsNull(inputs.Diagram)
        Assert.IsNull(inputs.Source)
        Assert.AreEqual(-1, inputs.EditingRun)
    End Sub

    ''' <summary>ソースでなかった所からなしになっても、頼んだ入力欄は消さない（ランの文字を終えただけ）。</summary>
    <TestMethod>
    Public Sub EndingRunKeepsRequests()
        Dim inputs As PageEditInputs = Filled()
        inputs.ApplyState(PageEditStateKind.Run, 2)
        inputs.Insert = PageEditInsert.ForParagraph(Token, 1, 2, False)
        Assert.AreEqual(PageEditStateKind.Run, inputs.ApplyState(PageEditStateKind.None, 2))
        Assert.IsNotNull(inputs.Insert)
        Assert.IsNotNull(inputs.Source)
    End Sub

    ''' <summary>確定は、頼んだ入力欄と目印・ブロック（と、上か下か）が合うものだけを受ける。</summary>
    <TestMethod>
    Public Sub CommitsMatchOnlyTheRequestedInput()
        Dim source As New SourceEditRequest(Token, 4)
        Assert.IsTrue(source.Matches(SourceCommit(4)))
        Assert.IsFalse(source.Matches(SourceCommit(5)))
        Assert.IsFalse(source.Matches(SourceCommit(4, "{""below"":true}")), "Markdown を追加の確定は、ソースの編集に合わない")
        Assert.IsFalse(source.Matches(Nothing))
        Dim markdown As New MarkdownInsertRequest(Token, 2, True)
        Assert.IsTrue(markdown.Matches(SourceCommit(2, "{""below"":true}")))
        Assert.IsFalse(markdown.Matches(SourceCommit(2, "{""below"":false}")))
        Assert.IsFalse(markdown.Matches(SourceCommit(3, "{""below"":true}")))
        Assert.IsFalse(markdown.Matches(SourceCommit(2)), "ふつうのソースの確定は、Markdown を追加に合わない")
        Dim other As PageEditSource = PageEditMessages.ReadSourceCommit("{""type"":""editsourcecommit"",""token"":""ffff0000"",""block"":4,""text"":""x""}")
        Assert.IsFalse(source.Matches(other), "目印が違う")
    End Sub

    ''' <summary>図の確定は、目印・ブロックが合い、中身があるものだけを受ける（図を開く頼みは、中身がないので受けない）。</summary>
    <TestMethod>
    Public Sub DiagramCommitNeedsText()
        Dim request As New DiagramEditRequest(Token, 3)
        Assert.IsTrue(request.Matches(PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""" & Token & """,""block"":3,""text"":""graph""}")))
        Assert.IsFalse(request.Matches(PageEditMessages.ReadDiagramCommit("{""type"":""editdiagramcommit"",""token"":""" & Token & """,""block"":4,""text"":""graph""}")))
        Assert.IsFalse(request.Matches(PageEditMessages.ReadDiagramOpen("{""type"":""editdiagramopen"",""token"":""" & Token & """,""block"":3}")))
        Assert.IsFalse(request.Matches(Nothing))
    End Sub

End Class
