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
<Assembly: Guid("400f3aeb-1b91-4bd1-abc5-b5b0be984241")>

' アセンブリのバージョン情報は次の 4 つの値で構成されています:
'
'      メジャー バージョン
'      マイナー バージョン
'      ビルド番号
'      Revision
'

<Assembly: AssemblyVersion("0.9.10.0")>
<Assembly: AssemblyFileVersion("0.9.10.0")>
