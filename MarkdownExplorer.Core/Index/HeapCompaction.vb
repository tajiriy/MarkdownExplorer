Imports System.Runtime

Namespace Index

    ''' <summary>
    ''' 名前索引の読み込み・スキャンを終えた後に、LOH（大きなオブジェクトのヒープ）を 1 回圧縮する（04 §4.1、07 §4 の 3、M4-188）。
    ''' スナップショットの読み込み（作り直す一時的な配列）と再スキャン（列挙の結果の一時的なゴミ）の後は、LOH に空きが残り、GC が持ったままになるため。
    ''' </summary>
    Public NotInheritable Class HeapCompaction

        Private Sub New()
        End Sub

        ''' <summary>次の GC で LOH を圧縮するようにして、GC を 1 回行う（その間はどのスレッドも止まる。100 万件で数十 ms。05 §1 の M4 の表）。</summary>
        Public Shared Sub CompactOnce()
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce
            GC.Collect()
        End Sub

    End Class

End Namespace
