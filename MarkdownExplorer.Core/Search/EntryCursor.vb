Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 走査中の項目（検索のスレッドごとに 1 つ。複数のスレッドで共有しない）。<see cref="NameIndex.GetEntryChunk"/> の塊と、その中の位置を持ち、
    ''' 名前プールの中の名前の場所を引いておく。
    ''' </summary>
    Friend NotInheritable Class EntryCursor

        Private ReadOnly _index As NameIndex
        Private _entries As EntryChunk
        Private _position As Integer

        ''' <summary><see cref="LoadParentPath"/> で引いた親の番号（同じ親なら引き直さない。まだ引いていなければ -2）。</summary>
        Private _loadedParent As Integer = -2
        Private _parentSlot As Integer

        Public Sub New(index As NameIndex)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
        End Sub

        ''' <summary>走査する塊を替える。</summary>
        Public Sub SetChunk(entries As EntryChunk)
            _entries = entries
        End Sub

        ''' <summary>塊の中の position 番目の項目へ移る。</summary>
        Public Sub MoveTo(position As Integer)
            _position = position
            Parent = _entries.Parents(position)
            Flags = _entries.Flags(position)
            Dim offset As Integer = _entries.NormalizedOffsets(position)
            NormalizedChars = _index.NormalizedNames.GetChunk(offset >> NamePool.ChunkShift)
            NormalizedStart = offset And (NamePool.ChunkSize - 1)
            NormalizedLength = _entries.NormalizedLengths(position)
            Dim nameOffset As Integer = _entries.NameOffsets(position)
            DisplayChars = _index.Names.GetChunk(nameOffset >> NamePool.ChunkShift)
            DisplayStart = nameOffset And (NamePool.ChunkSize - 1)
            DisplayLength = _entries.NameLengths(position)
            ' ルートのフォルダは、ルートのパスの最後の部分を名前にする（07 §1 #47。フルパスに当てる語は、フォルダのパスのキャッシュを使う）
            If Parent < 0 AndAlso (Flags And EntryFlags.Directory) <> 0 Then
                Dim normalizedEnd As Integer = NormalizedStart + NormalizedLength
                NormalizedStart = RootName.NameStart(NormalizedChars, NormalizedStart, NormalizedLength)
                NormalizedLength = normalizedEnd - NormalizedStart
                Dim displayEnd As Integer = DisplayStart + DisplayLength
                DisplayStart = RootName.NameStart(DisplayChars, DisplayStart, DisplayLength)
                DisplayLength = displayEnd - DisplayStart
            End If
        End Sub

        ''' <summary>項目の番号。</summary>
        Public ReadOnly Property EntryIndex As Integer
            Get
                Return _entries.Start + _position
            End Get
        End Property

        ''' <summary>
        ''' 親のフォルダのパス（検索用のフルパス）を <see cref="ParentPathChars"/>・<see cref="ParentPathStart"/>・<see cref="ParentPathLength"/> に引き、
        ''' 親のフォルダの番号を返す（親がなければ -1）。直前に引いた親と同じなら引き直さない（同じフォルダの項目は続いて並ぶことが多い）。
        ''' </summary>
        Public Function LoadParentPath() As Integer
            If Parent <> _loadedParent Then
                _loadedParent = Parent
                _parentSlot = If(Parent < 0, -1, _index.GetFolderSlot(Parent))
                If _parentSlot >= 0 Then
                    _index.GetFolderPath(_parentSlot, ParentPathChars, ParentPathStart, ParentPathLength)
                    ParentOmitsSeparator = _index.EndsWithSeparator(Parent)
                End If
            End If
            Return _parentSlot
        End Function

        ''' <summary>
        ''' 項目の検索用のフルパスを chars・start・length に引く。フォルダはフォルダのパスのキャッシュ、ファイルは「親のパス + <c>\</c> + 名前」を
        ''' 作業用の配列に組み立てる（親がドライブの直下 <c>C:\</c> なら <c>\</c> は足さない）。作業用の配列は、次に呼ぶまで使える。
        ''' </summary>
        Public Sub LoadFullPath(ByRef chars As Char(), ByRef start As Integer, ByRef length As Integer)
            If (Flags And EntryFlags.Directory) <> 0 Then
                _index.GetFolderPath(_index.GetFolderSlot(EntryIndex), chars, start, length)
                Return
            End If
            If LoadParentPath() < 0 Then
                ' 親のないファイルはない（ルートはフォルダ）が、あれば名前をそのまま
                chars = NormalizedChars
                start = NormalizedStart
                length = NormalizedLength
                Return
            End If
            Dim needed As Integer = ParentPathLength + 1 + NormalizedLength
            If _pathBuffer Is Nothing OrElse _pathBuffer.Length < needed Then _pathBuffer = New Char(Math.Max(needed, 1024) - 1) {}
            Array.Copy(ParentPathChars, ParentPathStart, _pathBuffer, 0, ParentPathLength)
            Dim position As Integer = ParentPathLength
            If Not ParentOmitsSeparator Then
                _pathBuffer(position) = "\"c
                position += 1
            End If
            Array.Copy(NormalizedChars, NormalizedStart, _pathBuffer, position, NormalizedLength)
            chars = _pathBuffer
            start = 0
            length = position + NormalizedLength
        End Sub

        ''' <summary>ファイルのフルパスを組み立てる作業用の配列（<see cref="LoadFullPath"/>）。</summary>
        Private _pathBuffer As Char()

        ''' <summary>親がドライブの直下（<c>C:\</c>）で、子との間に <c>\</c> を足さない（<see cref="LoadParentPath"/> で引く）。</summary>
        Public ParentOmitsSeparator As Boolean

        ''' <summary>親の番号（ルートは -1）。</summary>
        Public Parent As Integer

        ''' <summary>属性。</summary>
        Public Flags As EntryFlags

        ''' <summary>検索用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public NormalizedChars As Char()
        Public NormalizedStart As Integer
        Public NormalizedLength As Integer

        ''' <summary>表示用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public DisplayChars As Char()
        Public DisplayStart As Integer
        Public DisplayLength As Integer

        ''' <summary>親のフォルダの検索用のフルパスがある塊と、その中の位置・長さ（<see cref="LoadParentPath"/> で引く）。</summary>
        Public ParentPathChars As Char()
        Public ParentPathStart As Integer
        Public ParentPathLength As Integer

    End Class

End Namespace
