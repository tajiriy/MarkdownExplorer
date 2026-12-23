Imports Microsoft.Data.Sqlite

Namespace QuickAccess

    ''' <summary>ピン 1 つ（02 §4.2）。</summary>
    Public NotInheritable Class Pin

        Friend Sub New(id As Long, groupId As Long, path As String, [alias] As String, isFolder As Boolean, createdAt As DateTime, Optional displayPath As String = Nothing)
            Me.Id = id
            Me.GroupId = groupId
            Me.Path = path
            PathKey = AppDatabase.PathKey(path)
            Me.DisplayPath = If(AppDatabase.StoredDisplayPath(path, displayPath), path)
            Me.Alias = [alias]
            Me.IsFolder = isFolder
            Me.CreatedAt = createdAt
        End Sub

        Public ReadOnly Property Id As Long
        Public ReadOnly Property GroupId As Long
        ''' <summary>
        ''' 照合用の表記（索引のルートの表記。どちらもルートの外なら共有の表記。07 §1 #71・#83）。ピン留め済みかの判定・外す・付け替えの候補・並びのキー・
        ''' 索引の情報・場所の状態に使う（02 §4.2）。
        ''' </summary>
        Public ReadOnly Property Path As String
        ''' <summary>
        ''' 表示用の表記（ピン留めしたときの表記。07 §1 #315）。出す文字・ヒント・移る先・パスのコピー・ドラッグに使う（02 §4.2）。照合用と同じ表記なら
        ''' <see cref="Path"/> と同じ。
        ''' </summary>
        Public ReadOnly Property DisplayPath As String
        ''' <summary>表示用の表記が照合用の表記と違う（<see cref="DisplayPath"/> を別に覚えている）。</summary>
        Public ReadOnly Property HasDisplayPath As Boolean
            Get
                Return Not String.Equals(DisplayPath, Path, StringComparison.Ordinal)
            End Get
        End Property
        ''' <summary>パスの照合用のキー（<see cref="AppDatabase.PathKey"/>）。</summary>
        Public ReadOnly Property PathKey As String
        ''' <summary>別名（なければ Nothing。02 §4.2。検索の対象にもなる）。</summary>
        Public ReadOnly Property [Alias] As String
        Public ReadOnly Property IsFolder As Boolean
        ''' <summary>ピン留めした日時（UTC）。</summary>
        Public ReadOnly Property CreatedAt As DateTime

        Public Overrides Function ToString() As String
            Return If([Alias], DisplayPath)
        End Function

    End Class

End Namespace
