Imports System
Imports System.Reflection
Imports System.Runtime.InteropServices

' アセンブリに関する一般情報は以下を通して制御されます
' アセンブリに関連付けられている情報を変更するには、
' これらの属性値を変更してください。

' アセンブリ属性の値を確認します

<Assembly: AssemblyTitle("MarkdownExplorer")>
<Assembly: AssemblyDescription("")>
<Assembly: AssemblyCompany("")>
<Assembly: AssemblyProduct("MarkdownExplorer")>
<Assembly: AssemblyCopyright("Copyright ©  2026")>
<Assembly: AssemblyTrademark("")>

<Assembly: ComVisible(False)>

' Windows 連携の実装（Platform）を、一時フォルダで単体テストするため
<Assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MarkdownExplorer.Tests")>

'このプロジェクトが COM に公開される場合、次の GUID が typelib の ID になります
' VB のアプリケーションフレームワークの単一インスタンスは、この GUID と版の先頭 2 つ（Major.Minor）で同じアプリかを見分ける（04 §10）。
' Debug ビルドは別の GUID にして、利用者が使っている Release と並べて起動できるようにする（アプリでの確認。08 §1。M4-197）。
' Release の GUID は変えない（単体テスト SingleInstanceIdentityTests が見張る）。プロジェクトのプロパティの「アセンブリ情報」で GUID を変えない。
#If DEBUG Then
<Assembly: Guid("abd32c09-027c-4c6d-aa46-17b2c7e99ffa")>
#Else
<Assembly: Guid("400f3aeb-1b91-4bd1-abc5-b5b0be984241")>
#End If

' アセンブリのバージョン情報は次の 4 つの値で構成されています:
'
'      メジャー バージョン
'      マイナー バージョン
'      ビルド番号
'      Revision
'

<Assembly: AssemblyVersion("0.9.25.0")>
<Assembly: AssemblyFileVersion("0.9.25.0")>
