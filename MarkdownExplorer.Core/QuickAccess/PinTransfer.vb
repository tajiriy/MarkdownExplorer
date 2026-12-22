Imports MarkdownExplorer.Core.Index
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace QuickAccess

    ''' <summary>ピンのインポートで、ファイルを取り込めないわけ（M3-46）。</summary>
    Public Enum PinImportProblem
        ''' <summary>取り込める。</summary>
        None
        ''' <summary>JSON として読めない・壊れている（名前のないグループ、パスのないピン、この版より新しい形など）。</summary>
        Unreadable
        ''' <summary>JSON だが、ピンの書き出しではない（<c>groups</c> がない。設定の書き出しなど）。</summary>
        NotPins
    End Enum

    ''' <summary>ピンのファイルを読んだ結果（<see cref="PinTransfer.Parse"/>）。</summary>
    Public NotInheritable Class PinImportFile

        Public Sub New(export As PinExport, problem As PinImportProblem, Optional message As String = Nothing)
            Me.Export = export
            Me.Problem = problem
            Me.Message = message
        End Sub

        ''' <summary>読んだピン・グループ（取り込めないときは Nothing）。</summary>
        Public ReadOnly Property Export As PinExport
        Public ReadOnly Property Problem As PinImportProblem
        ''' <summary>読めなかったわけ（<see cref="PinImportProblem.Unreadable"/> のとき。なければ Nothing）。</summary>
        Public ReadOnly Property Message As String

    End Class

    ''' <summary>足すピンのパスをそろえた結果（<see cref="PinTransfer.Prepare"/>）。</summary>
    Public NotInheritable Class PreparedPinImport

        Public Sub New(export As PinExport, invalidCount As Integer, Optional limitProblem As String = Nothing)
            Me.Export = export
            Me.InvalidCount = invalidCount
            Me.LimitProblem = limitProblem
        End Sub

        ''' <summary>件数・長さの上限（<see cref="PinTransfer.MaxPins"/> など）を超えていて取り込めないときの、そのわけ。なければ Nothing（そのとき Export は元のまま）。</summary>
        Public ReadOnly Property LimitProblem As String

        ''' <summary>パスをそろえたピン・グループ（使えないパスのピンは除いてある）。</summary>
        Public ReadOnly Property Export As PinExport
        ''' <summary>使えないパス（絶対パスでない、<c>\\?\</c> 付きなど）なので除いたピンの数。</summary>
        Public ReadOnly Property InvalidCount As Integer

    End Class

    ''' <summary>
    ''' ピンのエクスポート／インポート（02 §4.2。07 §1 #182・#242。M3-46）。インポートは今のピンに足すだけで、足し方の決まりは <see cref="PinImportPlan"/>。
    ''' </summary>
    Public NotInheritable Class PinTransfer

        Private Sub New()
        End Sub

        ''' <summary>取り込めるピンの数（手で書いたファイルや壊れたファイルで、サイドバーと確かめを重くしないため。S-04）。</summary>
        Public Const MaxPins As Integer = 2000
        ''' <summary>取り込めるグループの数。</summary>
        Public Const MaxGroups As Integer = 200
        ''' <summary>グループ名と別名の長さ（文字数）の上限。</summary>
        Public Const MaxNameLength As Integer = 200

        ''' <summary>
        ''' 取り込むファイルの JSON を読む。JSON として読めない・壊れているものは <see cref="PinImportProblem.Unreadable"/>、<c>groups</c>（大文字小文字は
        ''' 区別しない）のないオブジェクトは <see cref="PinImportProblem.NotPins"/>。例外は外へ出さない。
        ''' </summary>
        Public Shared Function Parse(json As String) As PinImportFile
            If String.IsNullOrWhiteSpace(json) Then Return New PinImportFile(Nothing, PinImportProblem.Unreadable, "ファイルが空です。")
            Dim root As JToken
            Try
                root = JToken.Parse(json)
            Catch ex As JsonException
                Return New PinImportFile(Nothing, PinImportProblem.Unreadable, ex.Message)
            End Try
            Dim obj As JObject = TryCast(root, JObject)
            If obj Is Nothing Then Return New PinImportFile(Nothing, PinImportProblem.Unreadable, "JSON のオブジェクトではありません。")
            If obj.Property("groups", StringComparison.OrdinalIgnoreCase) Is Nothing Then Return New PinImportFile(Nothing, PinImportProblem.NotPins)
            Try
                Return New PinImportFile(PinExportSerializer.Deserialize(json), PinImportProblem.None)
            Catch ex As PinExportFormatException
                Return New PinImportFile(Nothing, PinImportProblem.Unreadable, ex.Message)
            End Try
        End Function

        ''' <summary>
        ''' ピンにできるパスの形にそろえる（区切りを「\」に、末尾の区切りを除き、ドライブの文字を大文字に。<see cref="RootPath.Normalize"/>）。
        ''' ドライブか UNC の共有（<c>\\server\share</c>）以下の絶対パスでなければ Nothing。<c>\\?\</c>・<c>\\.\</c> の形も Nothing（02 §4.2）。
        ''' </summary>
        Public Shared Function NormalizePinPath(path As String) As String
            If String.IsNullOrWhiteSpace(path) Then Return Nothing
            Dim trimmed As String = path.Trim()
            Dim slashes As String = trimmed.Replace("/"c, "\"c)
            If slashes.StartsWith("\\?\", StringComparison.Ordinal) OrElse slashes.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            Return RootPath.Normalize(trimmed)
        End Function

        ''' <summary>
        ''' 足すピンのパスをそろえる（UI スレッドの外で）: 使えない形のパスのピンを除いて数え、ピンにできる形にそろえてから、resolvePath（割り当てたドライブと
        ''' 共有のうち、索引のルートの表記に読み替える。07 §1 #71）を当てて照合用の表記にする。グループは、ピンがなくなっても残す（足すかは
        ''' <see cref="PinImportPlan"/> が決める）。別名の前後の空白は除き、空なら外す。export は変えない。
        ''' 表示用の表記（07 §1 #315）: ファイルの <c>displayPath</c> は、そろえて読み替えると照合用の表記と同じ場所（<see cref="AppDatabase.PathKey"/>）に
        ''' なるときだけ使う（ドライブの割り当てが書き出した PC と違えば使わない）。<c>displayPath</c> のないピン（0.9.1 までの書き出し・手で書いたファイル）は、
        ''' ピン留めと同じく、ファイルの <c>path</c> の表記が照合用の表記と違えば、それを表示用にする。
        ''' </summary>
        Public Shared Function Prepare(export As PinExport, Optional resolvePath As Func(Of String, String) = Nothing) As PreparedPinImport
            If export Is Nothing Then Throw New ArgumentNullException(NameOf(export))
            Dim resolve As Func(Of String, String) =
                Function(value)
                    Dim resolved As String = If(resolvePath Is Nothing, value, resolvePath(value))
                    Return If(String.IsNullOrEmpty(resolved), value, resolved)
                End Function
            Dim limitProblem As String = CheckLimits(export)
            If limitProblem IsNot Nothing Then Return New PreparedPinImport(export, 0, limitProblem)
            Dim invalid As Integer = 0
            Dim groups As New List(Of PinExportGroup)()
            For Each group As PinExportGroup In If(export.Groups, New List(Of PinExportGroup)())
                If group Is Nothing Then Continue For
                Dim pins As New List(Of PinExportItem)()
                For Each item As PinExportItem In If(group.Pins, New List(Of PinExportItem)())
                    Dim normalized As String = If(item Is Nothing, Nothing, NormalizePinPath(item.Path))
                    If normalized Is Nothing Then
                        invalid += 1
                        Continue For
                    End If
                    Dim path As String = resolve(normalized)
                    Dim display As String
                    If String.IsNullOrWhiteSpace(item.DisplayPath) Then
                        display = normalized
                    Else
                        Dim normalizedDisplay As String = NormalizePinPath(item.DisplayPath)
                        Dim samePlace As Boolean = normalizedDisplay IsNot Nothing AndAlso
                            String.Equals(AppDatabase.PathKey(resolve(normalizedDisplay)), AppDatabase.PathKey(path), StringComparison.Ordinal)
                        display = If(samePlace, normalizedDisplay, Nothing)
                    End If
                    Dim [alias] As String = If(item.Alias, "").Trim()
                    pins.Add(New PinExportItem With {
                        .Path = path,
                        .DisplayPath = AppDatabase.StoredDisplayPath(path, display),
                        .Alias = If([alias].Length = 0, Nothing, [alias]),
                        .IsFolder = item.IsFolder,
                        .CreatedAt = item.CreatedAt})
                Next
                groups.Add(New PinExportGroup With {.Name = group.Name, .Collapsed = group.Collapsed, .Pins = pins})
            Next
            Return New PreparedPinImport(New PinExport With {.Version = export.Version, .ExportedAt = export.ExportedAt, .Groups = groups}, invalid)
        End Function

        ''' <summary>件数・長さの上限を超えていれば、そのわけ（超えていなければ Nothing）。</summary>
        Private Shared Function CheckLimits(export As PinExport) As String
            Dim groups As List(Of PinExportGroup) = If(export.Groups, New List(Of PinExportGroup)())
            If groups.Count > MaxGroups Then Return "グループが多すぎます（" & MaxGroups.ToString(Globalization.CultureInfo.InvariantCulture) & " 個まで）。"
            Dim pinCount As Integer = 0
            For Each group As PinExportGroup In groups
                If group Is Nothing Then Continue For
                If If(group.Name, "").Length > MaxNameLength Then Return "グループの名前が長すぎます（" & MaxNameLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字まで）。"
                For Each item As PinExportItem In If(group.Pins, New List(Of PinExportItem)())
                    pinCount += 1
                    If pinCount > MaxPins Then Return "ピンが多すぎます（" & MaxPins.ToString(Globalization.CultureInfo.InvariantCulture) & " 件まで）。"
                    If item IsNot Nothing AndAlso If(item.Alias, "").Length > MaxNameLength Then Return "別名が長すぎます（" & MaxNameLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字まで）。"
                Next
            Next
            Return Nothing
        End Function

    End Class

    ''' <summary>インポートで、ピンを足す先のグループ 1 つ（<see cref="PinImportPlan"/>）。</summary>
    Public NotInheritable Class PinImportGroupPlan

        Friend Sub New(existingGroupId As Long?, name As String, collapsed As Boolean)
            Me.ExistingGroupId = existingGroupId
            Me.Name = name
            Me.Collapsed = collapsed
        End Sub

        ''' <summary>足す先の今のグループ。Nothing なら、新しく作る。</summary>
        Public ReadOnly Property ExistingGroupId As Long?
        ''' <summary>グループの名前（新しく作るときの名前。前後の空白は除いてある）。</summary>
        Public ReadOnly Property Name As String
        ''' <summary>新しく作るときの折りたたみ（今のグループの折りたたみは変えない）。</summary>
        Public ReadOnly Property Collapsed As Boolean
        ''' <summary>足すピン（ファイルの順）。</summary>
        Public ReadOnly Property Pins As New List(Of PinExportItem)()

    End Class

    ''' <summary>
    ''' インポートでピン・グループをどう足すか（02 §4.2。07 §1 #182・#242。M3-46）。足すだけで、今のピン・グループは変えない。
    '''
    ''' - 同じ場所（<see cref="AppDatabase.PathKey"/>。表記は呼び出し側でそろえておく）が既にピン留めされていれば、足さずに今のピン（グループ・別名）を残す。
    '''   ファイルの中で同じ場所が 2 度出たら、最初のものを使う。
    ''' - 同じ名前のグループ（前後の空白を除き、大文字小文字を区別しない。並びの最初のもの）があれば、その最後に足す。ないグループは、今のグループの後ろに、
    '''   ファイルの順で作る（ピンのないグループも作る。グループの組み立ても持ってくる）。ファイルの中の同じ名前のグループは、1 つにまとめる。
    ''' - ファイルの「未分類」は、今の「未分類」（並びの最初のもの）に足す。今の「未分類」がなければ、足すピンがあるときだけ作る（空の「未分類」は表示しない）。
    '''   「未分類」と同じ名前のグループは、ほかに作らない。
    ''' </summary>
    Public NotInheritable Class PinImportPlan

        Private Sub New(groups As List(Of PinImportGroupPlan), alreadyPinnedCount As Integer)
            Me.Groups = groups
            Me.AlreadyPinnedCount = alreadyPinnedCount
            PinCount = groups.Sum(Function(group) group.Pins.Count)
            NewGroupCount = groups.Where(Function(group) Not group.ExistingGroupId.HasValue).Count()
        End Sub

        ''' <summary>足す先のグループ（ファイルの順。足すピンのない今のグループは含まない）。</summary>
        Public ReadOnly Property Groups As IReadOnlyList(Of PinImportGroupPlan)
        ''' <summary>足すピンの数。</summary>
        Public ReadOnly Property PinCount As Integer
        ''' <summary>新しく作るグループの数。</summary>
        Public ReadOnly Property NewGroupCount As Integer
        ''' <summary>もうピン留めしているので足さないピンの数（ファイルの中の 2 度目の場所は数えない）。</summary>
        Public ReadOnly Property AlreadyPinnedCount As Integer

        ''' <summary>何も足さない。</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return PinCount = 0 AndAlso NewGroupCount = 0
            End Get
        End Property

        ''' <summary>今のグループ（並べた順。ピンを含む）に export を足す計画を作る。</summary>
        ''' <exception cref="ArgumentException">名前のないグループがある。</exception>
        Public Shared Function Create(currentGroups As IEnumerable(Of PinGroup), export As PinExport) As PinImportPlan
            If currentGroups Is Nothing Then Throw New ArgumentNullException(NameOf(currentGroups))
            If export Is Nothing Then Throw New ArgumentNullException(NameOf(export))
            Dim current As List(Of PinGroup) = currentGroups.ToList()
            Dim pinned As New HashSet(Of String)(current.SelectMany(Function(group) group.Pins).Select(Function(pin) pin.PathKey), StringComparer.Ordinal)
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            Dim byName As New Dictionary(Of String, PinImportGroupPlan)(StringComparer.OrdinalIgnoreCase)
            Dim plans As New List(Of PinImportGroupPlan)()
            Dim alreadyPinned As Integer = 0
            For Each group As PinExportGroup In If(export.Groups, New List(Of PinExportGroup)())
                If group Is Nothing Then Continue For
                Dim name As String = If(group.Name, "").Trim()
                If name.Length = 0 Then Throw New ArgumentException("名前のないグループがあります。", NameOf(export))
                Dim plan As PinImportGroupPlan = Nothing
                If Not byName.TryGetValue(name, plan) Then
                    Dim isUncategorized As Boolean = name = PinStore.UncategorizedName
                    Dim existing As PinGroup = current.FirstOrDefault(
                        Function(item) If(isUncategorized, item.Name = PinStore.UncategorizedName, String.Equals(item.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                    plan = New PinImportGroupPlan(If(existing Is Nothing, CType(Nothing, Long?), existing.Id), name, group.Collapsed)
                    byName.Add(name, plan)
                    plans.Add(plan)
                End If
                For Each item As PinExportItem In If(group.Pins, New List(Of PinExportItem)())
                    If item Is Nothing OrElse String.IsNullOrEmpty(item.Path) Then Continue For
                    Dim key As String = AppDatabase.PathKey(item.Path)
                    If Not seen.Add(key) Then Continue For
                    If pinned.Contains(key) Then
                        alreadyPinned += 1
                        Continue For
                    End If
                    plan.Pins.Add(item)
                Next
            Next
            ' 足すピンのない今のグループと、足すピンのない新しい「未分類」は、何もしない
            plans.RemoveAll(Function(plan) plan.Pins.Count = 0 AndAlso (plan.ExistingGroupId.HasValue OrElse plan.Name = PinStore.UncategorizedName))
            Return New PinImportPlan(plans, alreadyPinned)
        End Function

    End Class

End Namespace
