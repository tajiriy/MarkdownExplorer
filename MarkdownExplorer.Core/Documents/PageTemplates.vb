Namespace Documents

    ''' <summary>
    ''' プレビュー・ビューワのページ（本文を差し込む入れ物。04 §7）。CSP はテンプレートの meta に書いてあり、読み込んだ後には緩められないので、外部の画像を
    ''' 読み込むかどうか（設定。05 §3 の Q8。M2-28）でテンプレートを選ぶ。2 つのテンプレートは、CSP の <c>img-src</c> に <c>https:</c> があるかだけが違う
    ''' （単体テストで確かめる）。
    ''' </summary>
    Public NotInheritable Class PageTemplates

        Private Sub New()
        End Sub

        ''' <summary>外部の画像を読み込まないテンプレート（img-src はアプリの資産・ローカルファイル・表示中のファイル・data: だけ）。</summary>
        Public Const StrictName As String = "template.html"

        ''' <summary>外部の画像（https）を読み込むテンプレート（img-src に https: を足したもの）。</summary>
        Public Const ExternalImagesName As String = "template-external.html"

        ''' <summary>外部の画像を読み込むときに、CSP の img-src に足す値。</summary>
        Public Const ExternalImageSource As String = "https:"

        ''' <summary>読み込むテンプレートの URI。allowExternalImages は外部の画像を読み込むか（サニタイズの判定と同じ値を使うこと）。</summary>
        Public Shared Function UriFor(allowExternalImages As Boolean) As String
            Return VirtualHosts.AppOrigin & If(allowExternalImages, ExternalImagesName, StrictName)
        End Function

    End Class

End Namespace
