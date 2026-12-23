Imports MarkdownExplorer.Core.Rules
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class RuleValidatorTests

    ''' <summary>環境変数の展開（このマシンの値に頼らない。知らない変数はそのまま残す）。</summary>
    Private Shared Function Expand(text As String) As String
        Return text.Replace("%LOCALAPPDATA%", "C:\Users\me\AppData\Local").Replace("%APPDATA%", "C:\Users\me\AppData\Roaming")
    End Function

    Private Shared Function Check(rule As ExclusionRule, ParamArray others As ExclusionRule()) As String
        Return RuleValidator.Validate(rule, others, AddressOf Expand)
    End Function

    ''' <summary>4 つの書き方（絶対パス・環境変数入りのパス・名前・ワイルドカード）と、4 つの種類を受け付ける。</summary>
    <TestMethod>
    Public Sub AcceptsValidRules()
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.Exclude, "D:\archive")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.Exclude, "\\nas\share\old")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.ExcludeContents, "%LOCALAPPDATA%\Packages")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.ExcludeContents, "node_modules")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.Exclude, "*.bak")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.DepthLimit, "D:\photos", 2)))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.DepthLimit, "D:\photos", Nothing)), "無制限の階層制限（上位の制限を上書きする）")
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.Exception, "%APPDATA%\Code\User")))
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.Exception, "C:\Windows\Fonts")))
    End Sub

    ''' <summary>名前・ワイルドカードの例外、展開できない環境変数、書き方の正しくない対象、空の対象、負の深さを拒む（02 §2.3）。</summary>
    <TestMethod>
    Public Sub RejectsInvalidRules()
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exception, "node_modules")), "パス")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exception, "*.md")), "パス")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exclude, "%NOSUCHVAR%\x")), "環境変数")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exception, "%NOSUCHVAR%\x")), "環境変数")
        ' 展開した結果が絶対パスにならない（相対パスになる）
        StringAssert.Contains(RuleValidator.Validate(New ExclusionRule(ExclusionKind.Exclude, "%RELATIVE%\x"), Nothing, Function(text) text.Replace("%RELATIVE%", "work")), "環境変数")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exclude, "work\old")), "書き方")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exclude, "D:\*.tmp")), "書き方")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exclude, "  ")), "入力")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.DepthLimit, "D:\photos", -1)), "深さ")
        Assert.IsNotNull(Check(New ExclusionRule() With {.Target = "D:\x"}), "種類がない")
    End Sub

    ''' <summary>同じ種類・同じ対象のルールの 2 つ目を拒む（大文字小文字・前後の空白・末尾の区切り・「/」の違いは同じとみなす）。種類が違えば受け付ける。</summary>
    <TestMethod>
    Public Sub RejectsDuplicates()
        Dim existing As New ExclusionRule(ExclusionKind.Exclude, "D:\Archive")
        StringAssert.Contains(Check(New ExclusionRule(ExclusionKind.Exclude, " d:/archive\ "), existing), "すでに")
        Assert.IsNull(Check(New ExclusionRule(ExclusionKind.ExcludeContents, "D:\Archive"), existing))
        Assert.IsTrue(RuleValidator.IsSame(New ExclusionRule(ExclusionKind.Exclude, "C:\"), New ExclusionRule(ExclusionKind.Exclude, "c:\")))
        Assert.IsFalse(RuleValidator.IsSame(New ExclusionRule(ExclusionKind.Exclude, "bin"), New ExclusionRule(ExclusionKind.Exclude, "obj")))
    End Sub

    ''' <summary>索引が空になるルール（すべてに当たるワイルドカード・ルートそのものの完全除外）は、足す前に確かめる注意を返す（B-ST-09）。</summary>
    <TestMethod>
    Public Sub CautionsAboutRulesThatEmptyTheIndex()
        Dim roots As String() = {"D:\work", "\\nas\share"}
        Dim expand As Func(Of String, String) = Function(text) text.Replace("%WORK%", "D:\work")
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "*"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "*.*"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "d:\WORK\"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "%WORK%"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "\\nas\share"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "**"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "?*"), roots, expand))
        Assert.IsNotNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "D:\"), roots, expand), "ルートを含むドライブ")
        Assert.IsNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "D:\other"), roots, expand), "ルートと関係のないフォルダ")
        Assert.IsNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "*.tmp"), roots, expand))
        Assert.IsNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "D:\work\old"), roots, expand))
        Assert.IsNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.ExcludeContents, "D:\work"), roots, expand), "中身だけの除外は、ルート自体は索引する")
        Assert.IsNull(RuleValidator.Caution(New ExclusionRule(ExclusionKind.Exclude, "D:\work"), Nothing, expand))
    End Sub

End Class
