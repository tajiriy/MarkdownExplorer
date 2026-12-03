Namespace Index

    ''' <summary>検索の範囲（「このフォルダ以下」。02 §3.3）にしたフォルダの、索引の対象としての状況（M1-88。<see cref="IndexService.GetScopeCoverage"/>）。</summary>
    Public Enum ScopeCoverage
        ''' <summary>フォルダの中身が索引の対象（除外ルールで一部が入っていないことはある）。</summary>
        Indexed
        ''' <summary>フォルダの中身は対象でないが、中に別のルートがある（そのルートの中だけを探す。「一部だけが索引の対象」）。</summary>
        [Partial]
        ''' <summary>対象外（ルートの外、除外・階層制限の範囲、中身を除外したフォルダ、再解析ポイント）。</summary>
        NotIndexed
    End Enum

End Namespace
