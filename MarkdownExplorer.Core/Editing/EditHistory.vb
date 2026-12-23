Namespace Editing

    ''' <summary>履歴の 1 組（置き換えと、当てたとき・戻したときの行のずれ。行がずれない組は Nothing）。</summary>
    Friend NotInheritable Class HistoryEntry

        Public Sub New(edit As TextEdit, forward As LineShift, backward As LineShift)
            Me.Edit = edit
            Me.Forward = forward
            Me.Backward = backward
        End Sub

        Public ReadOnly Property Edit As TextEdit
        Public ReadOnly Property Forward As LineShift
        Public ReadOnly Property Backward As LineShift

    End Class

    ''' <summary>
    ''' 簡易編集の元に戻す履歴（置き換えの組の並びと、当てている位置・保存した位置。04 §7.4。M4-290）。<see cref="EditSession"/> から分けたもの。
    ''' 続けて打った分をまとめる相手は、「直前に自分が積んだ組そのもの」で確かめる（始めの位置が同じだけでは、別の操作の組とまとめてしまう）。
    ''' </summary>
    Friend NotInheritable Class EditHistory

        Private ReadOnly _entries As New List(Of HistoryEntry)()
        Private ReadOnly _maxEntries As Integer
        ''' <summary>捨てた組の数（上限を超えたとき・履歴を捨てたとき。保存の位置の確かめに使う）。</summary>
        Private _dropped As Integer
        ''' <summary>当てている履歴の数（先頭からこの数まで。残りはやり直せるもの）。</summary>
        Private _position As Integer
        ''' <summary>保存した（読んだ）ときの _position（たどれなくなったら -1）。</summary>
        Private _savedPosition As Integer
        ''' <summary>最後にまとめた相手の組と、そのランと、ページが付けたフォーカスごとの番号（まとめないときは Nothing・-1）。</summary>
        Private _mergeEntry As HistoryEntry
        Private _mergeRun As Integer = -1
        Private _mergeGroup As Integer = -1

        Public Sub New(maxEntries As Integer)
            _maxEntries = maxEntries
        End Sub

        Public ReadOnly Property IsDirty As Boolean
            Get
                Return _position <> _savedPosition
            End Get
        End Property

        Public ReadOnly Property CanUndo As Boolean
            Get
                Return _position > 0
            End Get
        End Property

        Public ReadOnly Property CanRedo As Boolean
            Get
                Return _position < _entries.Count
            End Get
        End Property

        ''' <summary>当てている最後の組（なければ Nothing）。</summary>
        Public ReadOnly Property Last As HistoryEntry
            Get
                Return If(_position > 0, _entries(_position - 1), Nothing)
            End Get
        End Property

        ''' <summary>やり直すときの組（なければ Nothing）。</summary>
        Public ReadOnly Property [Next] As HistoryEntry
            Get
                Return If(_position < _entries.Count, _entries(_position), Nothing)
            End Get
        End Property

        Public ReadOnly Property Dropped As Integer
            Get
                Return _dropped
            End Get
        End Property

        ''' <summary>続けて打った分をまとめるのをやめる。</summary>
        Public Sub EndMerge()
            _mergeEntry = Nothing
            _mergeRun = -1
            _mergeGroup = -1
        End Sub

        ''' <summary>最後の組が、このランで続けてまとめている組そのものか（<see cref="EndMerge"/> の前に確かめる）。</summary>
        Public Function IsMergingRun(runIndex As Integer) As Boolean
            Return runIndex >= 0 AndAlso runIndex = _mergeRun AndAlso _mergeEntry IsNot Nothing AndAlso _position = _entries.Count AndAlso
                _position <> _savedPosition AndAlso ReferenceEquals(Last, _mergeEntry)
        End Function

        ''' <summary>最後の組を、置き換えた組にする（ランを消した記号を、まとめるとき）。</summary>
        Public Sub ReplaceLast(entry As HistoryEntry)
            _entries(_position - 1) = entry
        End Sub

        ''' <summary>
        ''' 打った文字の組を足す。同じランの同じ番号の、自分が積んだ組の続きなら、その組とまとめる（前の組の始め・消した文字のまま、入れた文字を今のランの
        ''' ソースにする。まとめた結果が元の文字と同じなら、組を捨ててまとめを終える）。保存した位置の直後はまとめない（保存した中身と、未保存の判定を
        ''' 崩さない）。打った文字は改行を含まないので、行はずれない。
        ''' </summary>
        Public Sub Record(edit As TextEdit, runIndex As Integer, group As Integer)
            If group = _mergeGroup AndAlso IsMergingRun(runIndex) AndAlso Last.Edit.Start = edit.Start Then
                Dim previous As HistoryEntry = Last
                If String.Equals(previous.Edit.Removed, edit.Inserted, StringComparison.Ordinal) Then
                    ' 打って消して、元の文字に戻った（組を捨てたら、その組とのまとめも終える。次の打鍵が前の操作の組と混ざらないように）
                    _entries.RemoveAt(_position - 1)
                    _position -= 1
                    EndMerge()
                Else
                    Dim merged As New HistoryEntry(New TextEdit(previous.Edit.Start, previous.Edit.Removed, edit.Inserted), Nothing, Nothing)
                    _entries(_position - 1) = merged
                    _mergeEntry = merged
                End If
                Return
            End If
            Dim entry As New HistoryEntry(edit, Nothing, Nothing)
            Push(entry)
            _mergeEntry = entry
            _mergeRun = runIndex
            _mergeGroup = group
        End Sub

        ''' <summary>履歴に新しい組を足す（やり直せる組は捨てる。上限を超えたら古いものを捨てる）。</summary>
        Public Sub Push(entry As HistoryEntry)
            If _position < _entries.Count Then
                _entries.RemoveRange(_position, _entries.Count - _position)
                ' 保存した位置が、捨てるやり直しの組の先にあれば、その中身へはもうたどれない（保存するまで未保存のまま）
                If _savedPosition > _position Then _savedPosition = -1
            End If
            _entries.Add(entry)
            _position += 1
            If _entries.Count > _maxEntries Then
                _entries.RemoveAt(0)
                _dropped += 1
                _position -= 1
                ' 先頭の組を捨てると位置が 1 つ前へずれる。保存した位置が先頭（0）なら、その中身は履歴から消えたので、たどれない
                _savedPosition = If(_savedPosition > 0, _savedPosition - 1, -1)
            End If
        End Sub

        ''' <summary>当てている位置を 1 つ戻す（元に戻した）。</summary>
        Public Sub StepBack()
            _position -= 1
        End Sub

        ''' <summary>当てている位置を 1 つ進める（やり直した）。</summary>
        Public Sub StepForward()
            _position += 1
        End Sub

        ''' <summary>
        ''' 履歴を捨てる（中身の合わない履歴を見つけたとき）。未保存の変更があるかは、捨てる前と同じにする（変更があれば、保存するまで未保存のまま）。
        ''' </summary>
        Public Sub Clear()
            Dim dirty As Boolean = IsDirty
            _entries.Clear()
            _dropped += 1
            _position = 0
            _savedPosition = If(dirty, -1, 0)
            EndMerge()
        End Sub

        ''' <summary>保存を終えた: 保存を始めたときの組の位置を保存した位置にする（その組が履歴にないときは、たどれない）。</summary>
        Public Sub MarkSaved(last As HistoryEntry, dropped As Integer)
            If last Is Nothing Then
                _savedPosition = If(dropped = _dropped, 0, -1)
            Else
                Dim index As Integer = _entries.IndexOf(last)
                _savedPosition = If(index >= 0, index + 1, -1)
            End If
        End Sub

        ''' <summary>今のソースの行を、保存した（読んだ）中身の行に直す（<see cref="EditSession.SavedLineOf"/>）。</summary>
        Public Function SavedLineOf(line As Integer) As Integer
            If _savedPosition < 0 OrElse _savedPosition = _position Then Return line
            Dim result As Integer = line
            If _savedPosition < _position Then
                For i As Integer = _position - 1 To _savedPosition Step -1
                    If _entries(i).Backward IsNot Nothing Then result = _entries(i).Backward.Apply(result)
                Next
            Else
                For i As Integer = _position To _savedPosition - 1
                    If _entries(i).Forward IsNot Nothing Then result = _entries(i).Forward.Apply(result)
                Next
            End If
            Return result
        End Function

    End Class

End Namespace
