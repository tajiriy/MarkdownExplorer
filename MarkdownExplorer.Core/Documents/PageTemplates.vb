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

        ''' <summary>コンパクト表示（プレビュー。02 §6.2。M2-31）の印（テンプレートの URL のクエリ。ページのスクリプトが見る）。</summary>
        Public Const CompactQuery As String = "?compact"

        ''' <summary>
        ''' 読み込むテンプレートの URI。allowExternalImages は外部の画像を読み込むか（サニタイズの判定と同じ値を使うこと）。compact はコンパクト表示か
        ''' （プレビューは True、ビューワは False）。
        ''' </summary>
        Public Shared Function UriFor(allowExternalImages As Boolean, Optional compact As Boolean = False) As String
            Return VirtualHosts.AppOrigin & If(allowExternalImages, ExternalImagesName, StrictName) & If(compact, CompactQuery, "")
        End Function

        ''' <summary>
        ''' uri が、<see cref="UriFor"/> が返す 4 つのテンプレートの URI のどれかと完全に一致するか（大文字小文字は区別しない）。ページの遷移を許すかの判定に使う。
        ''' アプリの資産の別の URL（図のリンクが指す <c>template-external.html</c>・<c>spec.md</c> など）は、本文の入れ物ではないので許さない（M4-284。S-05）。
        ''' </summary>
        Public Shared Function IsTemplateUri(uri As String) As Boolean
            If String.IsNullOrEmpty(uri) Then Return False
            For Each external As Boolean In {False, True}
                For Each compact As Boolean In {False, True}
                    If String.Equals(uri, UriFor(external, compact), StringComparison.OrdinalIgnoreCase) Then Return True
                Next
            Next
            Return False
        End Function

        ''' <summary>uri が、外部の画像を読み込むテンプレート（コンパクトを含む）の URI か（ホストの既定拒否が、いま表示しているページの種類を知るのに使う。M4-289）。</summary>
        Public Shared Function IsExternalImagesTemplateUri(uri As String) As Boolean
            If String.IsNullOrEmpty(uri) Then Return False
            Return String.Equals(uri, UriFor(True), StringComparison.OrdinalIgnoreCase) OrElse
                String.Equals(uri, UriFor(True, compact:=True), StringComparison.OrdinalIgnoreCase)
        End Function

    End Class

End Namespace
