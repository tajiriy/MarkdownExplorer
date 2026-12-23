# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。アプリの起動（Start-AppCheck）と後始末（Stop-AppCheck・Invoke-AppCheck）、2 つ目の起動。

function Get-SingleInstanceGuids {
    # 単一インスタンスの見分け（04 §10。M4-197）。Debug ビルドだけ GUID が違うので、利用者の Release と並べて起動できる。
    # GUID は AssemblyInfo.vb（正）から読む（道具に写さない。読めなければ止める）
    $path = Join-Path $script:RepoRoot 'MarkdownExplorer\My Project\AssemblyInfo.vb'
    $text = [IO.File]::ReadAllText($path)
    $pattern = '#If DEBUG Then\s*<Assembly: Guid\("(?<debug>[0-9A-Fa-f-]{36})"\)>\s*#Else\s*<Assembly: Guid\("(?<release>[0-9A-Fa-f-]{36})"\)>\s*#End If'
    $match = [regex]::Match($text, $pattern)
    if (-not $match.Success) { throw "AssemblyInfo.vb から Debug と Release の GUID を読めない（M4-197 の書き方が変わった）: $path" }
    return [pscustomobject]@{ Debug = $match.Groups['debug'].Value; Release = $match.Groups['release'].Value }
}

function Get-ExeIdentity([string]$Path) {
    # exe のメタデータに入っている GUID の文字列で見分ける。Debug・Release（M4-197 より前の Debug も Release と同じ）・Unknown
    $guids = Get-SingleInstanceGuids
    $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($Path))
    if ($text.IndexOf($guids.Debug, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return 'Debug' }
    if ($text.IndexOf($guids.Release, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return 'Release' }
    return 'Unknown'
}

function Get-OtherAppProcesses {
    # この道具が起動したもの以外の MarkdownExplorer。exe を読めないものは Unknown（同じ見分けかもしれないとみなす）
    $found = foreach ($process in @(Get-Process -Name MarkdownExplorer -ErrorAction SilentlyContinue)) {
        if ($script:AppPids.Contains([uint32]$process.Id)) { continue }
        $path = $null
        try { $path = $process.Path } catch { $path = $null }
        $identity = 'Unknown'
        if ($path -and (Test-Path -LiteralPath $path)) {
            try { $identity = Get-ExeIdentity $path } catch { $identity = 'Unknown' }
        }
        [pscustomobject]@{ Pid = [uint32]$process.Id; Path = $path; Identity = $identity }
    }
    return @($found)
}

function Get-DataLockName([string]$Root) {
    # 本体の AppDataPaths.DataLockName と同じ作り方（保存先の根のパス〔末尾の区切りを除き大文字〕の SHA-256 の先頭 8 バイト）
    $key = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/').ToUpperInvariant()
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($key)) } finally { $sha.Dispose() }
    return 'Local\MarkdownExplorer.Data.' + (($hash[0..7] | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Test-DataLockHeld([string]$Root) {
    # 保存先の印（名前付きミューテックス）があるか。アプリは起動の直後（窓を出す前）に、使う保存先の印を取る（04 §10）
    $mutex = $null
    if ([Threading.Mutex]::TryOpenExisting((Get-DataLockName $Root), [ref]$mutex)) {
        $mutex.Dispose()
        return $true
    }
    return $false
}

function Get-DataDirSnapshot([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    $prefix = $Path.Length
    return @(Get-ChildItem -LiteralPath $Path -Recurse -Force -File -ErrorAction SilentlyContinue |
        Sort-Object FullName |
        ForEach-Object { '{0}|{1}|{2}' -f $_.FullName.Substring($prefix), $_.Length, $_.LastWriteTimeUtc.Ticks })
}

function ConvertTo-ArgumentString([string[]]$Items) {
    $quoted = foreach ($item in $Items) {
        if ($item -match '[\s"]' -or $item -eq '') {
            $escaped = ($item -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1'
            '"' + $escaped + '"'
        } else { $item }
    }
    return ($quoted -join ' ')
}

function Start-AppCheck {
    <#
    .SYNOPSIS
        Debug ビルドのアプリを、確認用の保存先で起動し、最初の窓が出るまで待つ。ふつうは Invoke-AppCheck を使う。
    .PARAMETER Arguments
        アプリへの引数（フォルダか .md のパス）。Markdown 以外のファイルは渡さない。
    .PARAMETER CopyBuild
        Debug の出力を確認用のフォルダに写してから起動する（自動更新で置き換えまで確かめるとき。04 §13）。
    .PARAMETER UpdateUrl
        自動更新の確かめ先（http://127.0.0.1:<port>/... の偽のサーバーだけ）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Workspace,
        [string[]]$Arguments = @(),
        [string]$ExePath = $script:DefaultExe,
        [switch]$CopyBuild,
        [string]$UpdateUrl,
        [int]$TimeoutSec = 30
    )
    if (-not (Test-Path -LiteralPath $ExePath)) { throw "exe がない（先に .\build.ps1 を実行する）: $ExePath" }
    $exe = [IO.Path]::GetFullPath($ExePath)
    # Release は MDEXPLORER_DEBUG_DATA_DIR を読まず、本物の保存先を使う。名前は #If DEBUG の中にだけあるので、exe の中身で見分ける
    if ((Split-Path $exe -Leaf) -ne 'MarkdownExplorer.exe' -or -not [MdxAppCheck.Win32]::ContainsUtf16($exe, 'MDEXPLORER_DEBUG_DATA_DIR')) {
        throw "Debug ビルドの MarkdownExplorer.exe だけを使う（Release は本物の保存先を使う）: $exe"
    }
    # 単一インスタンスの見分けが同じ MarkdownExplorer が起動していると、引数がそちらに渡る。利用者の Release（と M4-197 より前の Debug）は
    # 見分けが違うので、起動していても並べて確かめられる（M4-197・M4-198）
    if ((Get-ExeIdentity $exe) -ne 'Debug') {
        throw "Debug の単一インスタンスの見分け（M4-197）がない exe（Release と同じ見分けなので、利用者のアプリに引数が渡りうる）。.\build.ps1 でビルドし直す: $exe"
    }
    $others = @(Get-OtherAppProcesses)
    $blocking = @($others | Where-Object { $_.Identity -ne 'Release' })
    if ($blocking.Count -gt 0) {
        throw ('同じ見分けの MarkdownExplorer（Debug のビルド、または exe を見分けられないもの）が起動している（' +
               (($blocking | ForEach-Object { 'PID {0} {1} {2}' -f $_.Pid, $_.Identity, $_.Path }) -join '、') +
               '）。引数がそちらに渡るので確かめない。ほかの確認が終わるのを待つか、ユーザーに終了を頼む。')
    }
    if ($others.Count -gt 0) {
        Write-Host ('利用者の MarkdownExplorer が起動している（' + (($others | ForEach-Object { 'PID ' + $_.Pid }) -join '、') +
                    '）。見分けが違うので並べて起動する。本物の保存先はそちらが書き換えるので、終わったときの比べは参考にとどまる')
    }
    if (-not (Test-WorkspaceRemovable $Workspace.WorkDir)) {
        throw "New-AppCheckWorkspace で作った確認用のフォルダを渡す: $($Workspace.WorkDir)"
    }
    foreach ($arg in $Arguments) {
        if (-not $arg -or -not (Test-Path -LiteralPath $arg -PathType Leaf)) { continue }
        Assert-SafeToOpen -Path $arg
        if (-not (Test-InsideWorkspace -Path $arg -WorkDir $Workspace.WorkDir)) {
            throw "ファイルは確認用のフォルダの中のものだけを渡す（ビューワの編集モードで書き換えうる）: $arg"
        }
    }
    if ($UpdateUrl -and $UpdateUrl -notmatch '^http://127\.0\.0\.1:\d+/') {
        throw "更新の確かめ先は http://127.0.0.1:<port>/ の偽のサーバーだけにする: $UpdateUrl"
    }
    if ($CopyBuild) {
        # app がすでにあるとき（2 回目以降の起動）に Copy-Item -Destination app すると、中に入れ子（app\Debug）で写り、前の写しの exe を起動してしまう。
        # 毎回、まだない名前（app・app2・app3...）へ、出力の中身を写す（-RemoveWorkDir でまとめて消える）
        $appDir = Join-Path $Workspace.WorkDir 'app'
        for ($n = 2; (Test-Path -LiteralPath $appDir); $n++) { $appDir = Join-Path $Workspace.WorkDir "app$n" }
        [void][IO.Directory]::CreateDirectory($appDir)
        Copy-Item -Path (Join-Path (Split-Path $exe) '*') -Destination $appDir -Recurse -Force
        $exe = Join-Path $appDir (Split-Path $exe -Leaf)
        if (-not (Test-Path -LiteralPath $exe)) { throw "出力を写した先に exe がない: $exe" }
    }

    $snapshot = Get-DataDirSnapshot $script:RealDataDir
    $psi = New-Object Diagnostics.ProcessStartInfo($exe)
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = Split-Path $exe
    $psi.Arguments = ConvertTo-ArgumentString $Arguments
    $psi.EnvironmentVariables['MDEXPLORER_DEBUG_DATA_DIR'] = $Workspace.DataDir
    if ($UpdateUrl) { $psi.EnvironmentVariables['MDEXPLORER_DEBUG_UPDATE_URL'] = $UpdateUrl }
    # 利用者のクリップボードは、アプリが書く前に退避する（08 §1）
    $clipboard = Save-UserClipboard
    $process = [Diagnostics.Process]::Start($psi)
    [void]$script:AppPids.Add([uint32]$process.Id)

    $session = [pscustomobject]@{
        Process      = $process
        Pid          = [uint32]$process.Id
        Exe          = $exe
        WorkDir      = $Workspace.WorkDir
        DataDir      = $Workspace.DataDir
        FilesDir     = $Workspace.FilesDir
        ShotsDir     = $Workspace.ShotsDir
        LogsDir      = Join-Path $Workspace.DataDir 'logs'
        RealSnapshot = $snapshot
        OtherApps    = $others
        MainWindow   = [IntPtr]::Zero
        Clipboard    = $clipboard
        # 確かめのモニター（$null なら OS に任せる）と、Get-AppWindow が一度見た窓（Move-NewWindowOntoScreen。M4-252）
        Screen       = $(if ($Workspace.PSObject.Properties['Screen']) { $Workspace.Screen } else { $null })
        SeenWindows  = New-Object 'System.Collections.Generic.HashSet[long]'
    }
    try {
        $main = Wait-AppWindow -Session $session -Title '*MarkdownExplorer*' -TimeoutSec $TimeoutSec
        $session.MainWindow = $main.Handle
        if ($main.Title -like 'はじめの設定*') { Write-Warning '初回セットアップが出た（settings.json の Indexing.SetupCompleted を見直す）' }
        # 窓が出たときには、アプリは使う保存先の印を取っている（04 §10）。確認用の保存先の印がなければ、本物の保存先を使っているかもしれない
        if (-not (Test-DataLockHeld $Workspace.DataDir)) {
            throw "アプリが確認用の保存先（$($Workspace.DataDir)）の印を取っていない。本物の保存先を使っているかもしれないので止める"
        }
    } catch {
        $boxes = @(Get-MessageBox -Session $session)
        if ($boxes.Count -gt 0) { Write-Warning ('起動中にダイアログが出ている: ' + $boxes[0].Title + ' / ' + $boxes[0].Text) }
        [void](Stop-AppCheck -Session $session)
        throw
    }
    return $session
}

function Stop-AppCheck {
    <#
    .SYNOPSIS
        アプリの窓に WM_CLOSE を送って終わるのを待ち（終わらなければ、起動したプロセスだけを止める）、本物の保存先が変わっていないかを比べる。
        RealDataUnchanged は、変わっていなければ True、変わっていれば False（ユーザーに報告する）。利用者の MarkdownExplorer が起動していて、
        変わっていたときは $null（そちらが書き換えるので比べられない。確認用のアプリが確認用の保存先を使ったことは、起動の後に印で確かめてある）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [int]$TimeoutSec = 15,
        [switch]$RemoveWorkDir
    )
    $process = $Session.Process
    $killed = $false
    # クリップボードの持ち主は、アプリを閉じる前に見る（閉じると持ち主の窓がなくなる）
    $clipboardOwner = [MdxAppCheck.ClipboardNative]::OwnerProcessId()
    if (-not $process.HasExited) {
        foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
            if ([MdxAppCheck.Win32]::IsWindowVisible($hwnd)) {
                [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            }
        }
        if (-not $process.WaitForExit($TimeoutSec * 1000)) {
            Write-Warning "アプリが $TimeoutSec 秒で終わらなかったので止めた（PID $($Session.Pid)。保存の確かめなどのダイアログが残っていないかを見直す）"
            $process.Kill()
            [void]$process.WaitForExit(5000)
            $killed = $true
        }
    }
    # 確認用のフォルダに写した exe（-CopyBuild）が自動更新で再起動していたら、その新しいプロセスも閉じる（残ると、フォルダも消せない）
    $restartedStopped = 0
    if (Test-InsideWorkspace -Path $Session.Exe -WorkDir $Session.WorkDir) {
        $restartedStopped = Stop-WorkspaceApp -WorkDir $Session.WorkDir -ExceptPid @($Session.Pid) -TimeoutSec $TimeoutSec
    }
    $after = @(Get-DataDirSnapshot $script:RealDataDir)
    $before = @($Session.RealSnapshot)
    $beforeSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($line in $before) { [void]$beforeSet.Add($line) }
    $afterSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($line in $after) { [void]$afterSet.Add($line) }
    $changes = @($before | Where-Object { -not $afterSet.Contains($_) } | ForEach-Object { '- ' + $_ }) +
               @($after | Where-Object { -not $beforeSet.Contains($_) } | ForEach-Object { '+ ' + $_ })
    # 利用者の MarkdownExplorer が起動していれば、本物の保存先はそちらが書き換えるので、変わっていても確認用のアプリのせいとは言えない
    # （確認用のアプリが確認用の保存先を使ったことは、起動の後に印で確かめてある）。そのときは $null（比べられない）を返す
    $otherRunning = (@($Session.OtherApps).Count -gt 0) -or (@(Get-OtherAppProcesses).Count -gt 0)
    if ($changes.Count -eq 0) {
        $unchanged = $true
    } elseif ($otherRunning) {
        $unchanged = $null
        Write-Warning ("本物の保存先（$script:RealDataDir）が確認の間に変わったが、利用者の MarkdownExplorer が起動していたので、比べられない" +
                       "（確認用のアプリは確認用の保存先の印を取っていた）:`n" + (($changes | Select-Object -First 20) -join "`n"))
    } else {
        $unchanged = $false
        Write-Warning ("本物の保存先（$script:RealDataDir）が確認の間に変わった。ユーザーに報告する:`n" + (($changes | Select-Object -First 20) -join "`n"))
    }
    [void]$script:AppPids.Remove($Session.Pid)
    # 確かめの間に、確認用のアプリか確かめのスクリプトがクリップボードを変えていたら、利用者のものに戻す（08 §1）
    $clipboard = $null
    if ($Session.PSObject.Properties['Clipboard'] -and $Session.Clipboard) {
        $clipboard = Restore-UserClipboard -Saved $Session.Clipboard -OwnerPids @($Session.Pid, [uint32]$PID) -Owner $clipboardOwner
    }
    if ($RemoveWorkDir) {
        if (Test-WorkspaceRemovable $Session.WorkDir) {
            # WebView2 のプロセスがアプリより少し遅れて終わり、保存先のファイルを手放すまで消せない
            for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $Session.WorkDir); $i++) {
                Remove-Item -LiteralPath $Session.WorkDir -Recurse -Force -ErrorAction SilentlyContinue
                if (Test-Path -LiteralPath $Session.WorkDir) { Start-Sleep -Milliseconds 500 }
            }
            if (Test-Path -LiteralPath $Session.WorkDir) { Write-Warning "確認用のフォルダを消せなかった: $($Session.WorkDir)" }
        } else {
            Write-Warning "New-AppCheckWorkspace が一時フォルダの中に作ったフォルダではないので消さない: $($Session.WorkDir)"
        }
    }
    return [pscustomobject]@{
        ExitCode          = $(if ($process.HasExited) { $process.ExitCode } else { $null })
        Killed            = $killed
        RestartedStopped  = $restartedStopped
        RealDataUnchanged = $unchanged
        RealDataChanges   = $changes
        OtherAppRunning   = $otherRunning
        ClipboardRestored = $clipboard
        WorkDir           = $Session.WorkDir
    }
}

function Invoke-AppCheck {
    <#
    .SYNOPSIS
        起動 → Body（引数にセッション）→ 後始末（押したままの修飾キーを離し、アプリを閉じ、本物の保存先を比べる。マウスのボタンは
        Send-RealClick・Send-RealDrag が自分で離す）。
        Body が失敗しても後始末をする。結果（Body の戻り値と後始末の結果）を返す。
    .NOTES
        呼び出しを Select-Object -First などにつながない（途中で止まり、後始末が走らない）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Workspace,
        [Parameter(Mandatory)][scriptblock]$Body,
        [string[]]$Arguments = @(),
        [string]$ExePath = $script:DefaultExe,
        [switch]$CopyBuild,
        [string]$UpdateUrl,
        [switch]$RemoveWorkDir
    )
    $session = Start-AppCheck -Workspace $Workspace -Arguments $Arguments -ExePath $ExePath -CopyBuild:$CopyBuild -UpdateUrl $UpdateUrl
    $output = $null
    $stop = $null
    try {
        $output = & $Body $session
    } finally {
        Reset-InputState
        $stop = Stop-AppCheck -Session $session -RemoveWorkDir:$RemoveWorkDir
        Write-Host ('後始末: 終了コード {0}、止めた {1}、本物の保存先は{2}' -f $stop.ExitCode, $stop.Killed, $(if ($stop.RealDataUnchanged -eq $true) { '変わっていない' } elseif ($null -eq $stop.RealDataUnchanged) { '比べられない（利用者のアプリが起動中。確認用の保存先を使ったことは印で確かめた）' } else { '変わった（要報告）' }))
    }
    return [pscustomobject]@{ Output = $output; Stop = $stop }
}

function Invoke-SecondLaunch {
    <#
    .SYNOPSIS
        起動中のアプリ（セッション）へ、同じ exe の 2 つ目の起動で引数を渡す（スタートメニュー・関連付けからの起動と同じ。2 つ目は単一インスタンスの
        仕組みで引数を渡して終わる）。2 つ目のプロセスが終わるのを待ち、終了コードを返す。
    .PARAMETER Arguments
        アプリへの引数（空なら引数なしの起動）。パスは確認用のフォルダの中のフォルダと .md だけ（`--` で始まるオプションは除く）。
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Session,
        [string[]]$Arguments = @(),
        [int]$TimeoutSec = 15
    )
    if ($Session.Process.HasExited) { throw 'アプリが終わっている（2 つ目の起動が、確認用でない 1 つ目として動いてしまう）' }
    foreach ($arg in $Arguments) {
        if (-not $arg -or $arg.StartsWith('--')) { continue }
        if (-not (Test-InsideWorkspace -Path $arg -WorkDir $Session.WorkDir)) {
            throw "パスは確認用のフォルダの中のものだけを渡す（ビューワの編集モードで書き換えうる）: $arg"
        }
        if (Test-Path -LiteralPath $arg -PathType Leaf) { Assert-SafeToOpen -Path $arg }
    }
    $psi = New-Object Diagnostics.ProcessStartInfo($Session.Exe)
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = Split-Path $Session.Exe
    $psi.Arguments = ConvertTo-ArgumentString $Arguments
    # 引数を渡して終わるので保存先は使わないが、渡しそこねて 1 つ目として動いても、本物の保存先を使わないように
    $psi.EnvironmentVariables['MDEXPLORER_DEBUG_DATA_DIR'] = $Session.DataDir
    $process = [Diagnostics.Process]::Start($psi)
    [void]$script:AppPids.Add([uint32]$process.Id)
    try {
        if (-not $process.WaitForExit($TimeoutSec * 1000)) {
            $process.Kill()
            [void]$process.WaitForExit(5000)
            throw "2 つ目の起動が $TimeoutSec 秒で終わらなかったので止めた（引数を渡せず、1 つ目として動いたかもしれない）"
        }
        return $process.ExitCode
    } finally {
        [void]$script:AppPids.Remove([uint32]$process.Id)
        $process.Dispose()
    }
}

function Invoke-DiagnosticsLaunch {
    <#
    .SYNOPSIS
        診断のコマンド（先頭の引数が --diag- で始まる起動。画面を出さずに測って終わる。04 §13）を、Debug の exe で別のプロセスとして走らせ、
        終わるのを待つ（M4-379）。アプリが起動中（-Session）でも、起動していなくても（-Workspace）走らせられる（診断のコマンドは、単一インスタンスの
        判定を通さない。04 §10）。判定を外しそこねて、ふつうのアプリとして動いても、本物の保存先を使わないように、確認用の保存先を環境変数で渡す。
        時間切れなら止めて、Exited = $false で返す（Exited・ExitCode・Seconds）。
    .PARAMETER Arguments
        先頭は --diag- で始まること（ふつうの起動には使えない。ふつうの起動は Invoke-AppCheck・Invoke-SecondLaunch）。
    .PARAMETER Environment
        足す環境変数（MDEXPLORER_DEBUG_INIT_ASSEMBLIES など。名前が MDEXPLORER_DEBUG_ で始まるものだけ）。
    #>
    [CmdletBinding()]
    param(
        $Session,
        $Workspace,
        [string]$ExePath = $script:DefaultExe,
        [Parameter(Mandatory)][string[]]$Arguments,
        [hashtable]$Environment,
        [int]$TimeoutSec = 60
    )
    if ($Arguments.Count -eq 0 -or -not $Arguments[0] -or -not $Arguments[0].StartsWith('--diag-', [StringComparison]::OrdinalIgnoreCase)) {
        throw '先頭の引数は --diag- で始める（ふつうの起動は Invoke-AppCheck・Invoke-SecondLaunch を使う）'
    }
    if ($Session -and $Workspace) { throw '-Session と -Workspace は、どちらか片方だけを渡す' }
    if ($Session) {
        # アプリが起動中のときの道（exe は、起動のときに確かめたセッションのものを使う。-ExePath は見ない）。アプリが終わった後は、
        # 下の守り（同じ見分けのほかのアプリの見張りなど）を通すために、-Workspace で呼ぶ
        if ($Session.Process.HasExited) { throw 'アプリが終わっている。アプリが起動していないときの診断のコマンドは、-Workspace で走らせる' }
        $exe = $Session.Exe
        $dataDir = $Session.DataDir
    } else {
        if (-not $Workspace) { throw '-Session か -Workspace を渡す' }
        if (-not (Test-Path -LiteralPath $ExePath)) { throw "exe がない（先に .\build.ps1 を実行する）: $ExePath" }
        $exe = [IO.Path]::GetFullPath($ExePath)
        # Start-AppCheck と同じ守り: Debug の exe だけ・Debug の見分けだけ・同じ見分けのほかのアプリがいないとき・確認用のフォルダだけ
        if ((Split-Path $exe -Leaf) -ne 'MarkdownExplorer.exe' -or -not [MdxAppCheck.Win32]::ContainsUtf16($exe, 'MDEXPLORER_DEBUG_DATA_DIR')) {
            throw "Debug ビルドの MarkdownExplorer.exe だけを使う（Release は本物の保存先を使う）: $exe"
        }
        if ((Get-ExeIdentity $exe) -ne 'Debug') { throw "Debug の単一インスタンスの見分け（M4-197）がない exe: $exe" }
        $blocking = @(Get-OtherAppProcesses | Where-Object { $_.Identity -ne 'Release' })
        if ($blocking.Count -gt 0) {
            throw ('同じ見分けの MarkdownExplorer が起動している（' + (($blocking | ForEach-Object { 'PID {0} {1}' -f $_.Pid, $_.Path }) -join '、') + '）。確かめない')
        }
        if (-not (Test-WorkspaceRemovable $Workspace.WorkDir)) { throw "New-AppCheckWorkspace で作った確認用のフォルダを渡す: $($Workspace.WorkDir)" }
        $dataDir = $Workspace.DataDir
    }
    $psi = New-Object Diagnostics.ProcessStartInfo($exe)
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WorkingDirectory = Split-Path $exe
    $psi.Arguments = ConvertTo-ArgumentString $Arguments
    $psi.EnvironmentVariables['MDEXPLORER_DEBUG_DATA_DIR'] = $dataDir
    if ($Environment) {
        foreach ($name in $Environment.Keys) {
            if (-not ([string]$name).StartsWith('MDEXPLORER_DEBUG_', [StringComparison]::Ordinal)) { throw "足せる環境変数は MDEXPLORER_DEBUG_ で始まるものだけ: $name" }
            $psi.EnvironmentVariables[[string]$name] = [string]$Environment[$name]
        }
    }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($psi)
    [void]$script:AppPids.Add([uint32]$process.Id)
    try {
        $exited = $process.WaitForExit($TimeoutSec * 1000)
        if (-not $exited) {
            # 終わらない（判定を外しそこねて、ふつうのアプリとして動いているかもしれない）。自分が起こしたものなので止める
            $process.Kill()
            [void]$process.WaitForExit(5000)
        }
        return [pscustomobject]@{ Exited = $exited; ExitCode = $(if ($exited) { $process.ExitCode } else { $null }); Seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 1) }
    } finally {
        [void]$script:AppPids.Remove([uint32]$process.Id)
        $process.Dispose()
    }
}

function Assert-SafeToOpen {
    <#
    .SYNOPSIS
        開いてよいもの（フォルダか .md）でなければ止める。Markdown 以外のファイルを開くと、ユーザーの既定のアプリで開いてしまう。
    #>
    param([Parameter(Mandatory)][string]$Path)
    if (Test-Path -LiteralPath $Path -PathType Container) { return }
    if ([IO.Path]::GetExtension($Path) -ieq '.md') { return }
    throw "Markdown 以外のファイルは開かない（ユーザーの既定のアプリで開いてしまう）: $Path"
}
