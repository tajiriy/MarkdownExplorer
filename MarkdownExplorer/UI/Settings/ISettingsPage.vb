Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定ウィンドウのページ（02 §10、M1-99）。ページは開いたときに今の設定を読み込み、利用者の変更を持つ。設定ウィンドウが OK・適用で、確かめてから
''' 設定に書き、保存する。
''' </summary>
Friend Interface ISettingsPage

    ''' <summary>まだ適用していない変更がある。</summary>
    ReadOnly Property IsDirty As Boolean

    ''' <summary>変更があるかが変わった（適用ボタンの有効・無効）。</summary>
    Event DirtyChanged As EventHandler

    ''' <summary>設定の今の値を、ページに入れる（開いたとき・適用した後。変更は捨てる）。</summary>
    Sub LoadFrom(settings As AppSettings)

    ''' <summary>
    ''' 取り込んだ設定（今の設定に、取り込む項目を重ねたもの。<see cref="Core.Settings.SettingsTransfer.Merge"/>）の値を、変更としてページに入れる（設定のインポート。
    ''' まだ適用しない。読み込んだときの値は変えないので、変更ありになる。02 §10。M3-45）。取り込まない項目（端末ごとの値など）の入力は触らない。
    ''' </summary>
    Sub ImportFrom(settings As AppSettings)

    ''' <summary>変更を確かめる（入力の誤りがあれば知らせて False。設定には書かない）。</summary>
    Function ValidateChanges() As Boolean

    ''' <summary>変更を settings に書く（UI スレッドで呼ぶ。I/O はしない）。</summary>
    Sub ApplyTo(settings As AppSettings)

    ''' <summary>書いた設定を保存し終えた後に、動いている部品へ反映する（索引のサービスへの差し替えなど。UI スレッドで呼ぶ。待たずに戻る）。</summary>
    Sub AfterApplied()

End Interface
