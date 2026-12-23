Imports System.Collections
Imports System.Reflection
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json

''' <summary>設定の項目の、インポートでの扱いの表（<see cref="SettingsImportCatalog"/>）の漏れの見張り（M4-358a。RF-13）。</summary>
<TestClass>
Public Class SettingsImportCatalogTests

    ''' <summary>節（AppSettings のプロパティで、設定の節のクラス）のプロパティ。Unknown（知らない項目）は表に入れない。</summary>
    Private Shared Function SectionProperties() As List(Of PropertyInfo)
        Return GetType(AppSettings).GetProperties().Where(Function(p) p.CanWrite AndAlso p.PropertyType.IsClass AndAlso p.PropertyType <> GetType(String) AndAlso p.Name <> "Unknown").ToList()
    End Function

    Private Shared Function LeafPaths() As List(Of String)
        Dim result As New List(Of String)()
        For Each prop As PropertyInfo In GetType(AppSettings).GetProperties()
            If prop.Name = "Unknown" OrElse Not prop.CanWrite Then Continue For
            If SectionProperties().Contains(prop) Then
                For Each leaf As PropertyInfo In prop.PropertyType.GetProperties().Where(Function(p) p.CanWrite)
                    If leaf.Name <> "Unknown" Then result.Add(prop.Name & "." & leaf.Name)
                Next
            Else
                result.Add(prop.Name)
            End If
        Next
        Return result
    End Function

    Private Shared Function Find(path As String) As SettingsImportEntry
        Dim section As String = path.Substring(0, If(path.Contains("."), path.IndexOf("."c), path.Length))
        Return SettingsImportCatalog.Entries.FirstOrDefault(Function(e) e.Path = path OrElse e.Path = section & ".*")
    End Function

    <TestMethod>
    Public Sub EveryAppSettingsItemIsClassified()
        Dim missing As List(Of String) = LeafPaths().Where(Function(path) Find(path) Is Nothing).ToList()
        Assert.AreEqual(0, missing.Count, "取り込む・取り込まないの分類がない項目（SettingsImportCatalog に足す）: " & String.Join(", ", missing))
    End Sub

    <TestMethod>
    Public Sub CatalogHasNoStaleOrDuplicateEntries()
        Dim paths As List(Of String) = LeafPaths()
        Dim sections As List(Of String) = SectionProperties().Select(Function(p) p.Name).ToList()
        For Each entry As SettingsImportEntry In SettingsImportCatalog.Entries
            If entry.Path.EndsWith(".*", StringComparison.Ordinal) Then
                CollectionAssert.Contains(sections, entry.Path.Substring(0, entry.Path.Length - 2), "ない節: " & entry.Path)
            Else
                CollectionAssert.Contains(paths, entry.Path, "ない項目: " & entry.Path)
            End If
            Assert.IsFalse(String.IsNullOrWhiteSpace(entry.Reason), "わけがない: " & entry.Path)
        Next
        Dim duplicated As List(Of String) = SettingsImportCatalog.Entries.GroupBy(Function(e) e.Path).Where(Function(g) g.Count() > 1).Select(Function(g) g.Key).ToList()
        Assert.AreEqual(0, duplicated.Count, String.Join(", ", duplicated))
    End Sub

    Private Shared Sub AddAll(list As List(Of Object), ParamArray values As Object())
        list.AddRange(values)
    End Sub

    ''' <summary>値を変える（変えられた型だけ。変えたら True）。</summary>
    Private Shared Function Mutate(target As Object, prop As PropertyInfo) As Boolean
        Dim before As String = JsonConvert.SerializeObject(prop.GetValue(target))
        Dim type As Type = prop.PropertyType
        Dim candidates As New List(Of Object)()
        Dim current As Object = prop.GetValue(target)
        If type = GetType(Boolean) Then
            candidates.Add(Not CBool(current))
        ElseIf type = GetType(Integer) Then
            AddAll(candidates, CInt(current) + 1, CInt(current) - 1, CInt(current) + 20, CInt(current) + 500)
        ElseIf type = GetType(Single) Then
            AddAll(candidates, CSng(current) + 1, CSng(current) - 1)
        ElseIf type = GetType(Double) Then
            AddAll(candidates, CDbl(current) + 0.5, CDbl(current) - 0.5)
        ElseIf type = GetType(String) Then
            AddAll(candidates, CStr(current) & "x", "mutated")
        ElseIf type.IsEnum Then
            For Each value As Object In [Enum].GetValues(type)
                candidates.Add(value)
            Next
        ElseIf Nullable.GetUnderlyingType(type) IsNot Nothing Then
            Dim inner As Type = Nullable.GetUnderlyingType(type)
            If inner = GetType(Integer) Then AddAll(candidates, If(current Is Nothing, 12, CInt(current) + 1), 14)
            If inner.IsEnum Then
                For Each value As Object In [Enum].GetValues(inner)
                    candidates.Add(value)
                Next
            End If
        ElseIf type.IsGenericType AndAlso type.GetGenericTypeDefinition() = GetType(List(Of )) Then
            Dim item As Type = type.GetGenericArguments()(0)
            Dim list As Object = Activator.CreateInstance(type)
            If item = GetType(String) Then
                CType(list, IList).Add(".mutated")
            ElseIf item = GetType(Integer) Then
                CType(list, IList).Add(7)
            ElseIf item.GetConstructor(Type.EmptyTypes) IsNot Nothing Then
                Dim element As Object = Activator.CreateInstance(item)
                Dim textProp As PropertyInfo = item.GetProperties().FirstOrDefault(Function(p) p.PropertyType = GetType(String) AndAlso p.CanWrite)
                If textProp IsNot Nothing Then textProp.SetValue(element, "mutated")
                CType(list, IList).Add(element)
            Else
                Return False
            End If
            candidates.Add(list)
        End If
        For Each candidate As Object In candidates
            prop.SetValue(target, candidate)
            If JsonConvert.SerializeObject(prop.GetValue(target)) <> before Then Return True
        Next
        prop.SetValue(target, current)
        Return False
    End Function

    ''' <summary>表のとおりに Merge が動く（取り込む項目は取り込み、取り込まない項目は今の値のまま）。</summary>
    <TestMethod>
    Public Sub MergeFollowsTheCatalog()
        Dim problems As New List(Of String)()
        Dim mutated As Integer = 0
        For Each sectionProp As PropertyInfo In SectionProperties()
            For Each leaf As PropertyInfo In sectionProp.PropertyType.GetProperties()
                If leaf.Name = "Unknown" OrElse Not leaf.CanWrite Then Continue For
                Dim path As String = sectionProp.Name & "." & leaf.Name
                Dim entry As SettingsImportEntry = Find(path)
                If entry Is Nothing Then Continue For
                Dim current As New AppSettings()
                Dim imported As New AppSettings()
                If Not Mutate(sectionProp.GetValue(imported), leaf) Then Continue For
                mutated += 1
                Dim merged As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=True)
                Dim mergedValue As String = JsonConvert.SerializeObject(leaf.GetValue(sectionProp.GetValue(merged)))
                Dim importedValue As String = JsonConvert.SerializeObject(leaf.GetValue(sectionProp.GetValue(imported)))
                Dim currentValue As String = JsonConvert.SerializeObject(leaf.GetValue(sectionProp.GetValue(current)))
                If entry.Imported AndAlso mergedValue <> importedValue Then problems.Add("取り込むはずが取り込まれない: " & path)
                If Not entry.Imported AndAlso mergedValue <> currentValue Then problems.Add("取り込まないはずが取り込まれる: " & path)
            Next
        Next
        Assert.IsTrue(mutated > 40, "値を変えられた項目が少ない: " & mutated.ToString())
        Assert.AreEqual(0, problems.Count, String.Join(" / ", problems))
    End Sub

End Class
