# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# Nextype IME (Windows の IME として入力欄に直接入力する。native\tip) を入れる / 外す。setup-ime.ps1 から読み込んで使う。
#   . .\meltype-ime.ps1
#   Install-NextypeIme -Source <x64・arm64・x86 と Register-Tip.ps1 があるフォルダー> [-Explain]
#   Uninstall-NextypeIme
# IME の登録は PC 全体の設定なので、ここだけ管理者権限を求める (UAC の確認が出る)。
# 「言語と地域」のキーボードの一覧に足すのは、ふつうの権限で (今のユーザーの設定なので)。

$NextypeImeTip = '0411:{41625C54-CE78-40D8-B935-D1198CED5F01}{4265531A-918E-41A8-8660-FA28E96CA0B5}'

# 64 ビットの Program Files (32 ビットの PowerShell から動かしても、64 ビットの方を使う)。
# 管理者として動かす Register-Tip.ps1 は、32 ビットの PowerShell で動いても 64 ビットの場所と regsvr32 を使う。
# 環境変数 (ProgramW6432 など) はユーザーが上書きできるので、Windows の設定 (HKLM) から読む
$NextypeProgramFiles = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64).OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion').GetValue('ProgramFilesDir')

# ARM64 の Windows か。管理者として動く Register-Tip.ps1 と同じく、Windows の設定 (HKLM) だけから読む
# (プロセスの環境変数は、x64 のエミュレーションでは AMD64 になり、ユーザーが上書きもできる。両側で食い違うと、確かめた DLL と登録する DLL が変わる)
function Test-Arm64Windows {
    return [Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment', 'PROCESSOR_ARCHITECTURE', '') -eq 'ARM64'
}

# この PC に登録する DLL のアーキテクチャ。ARM64 の Windows では、64 ビットは ARM64X の DLL (arm64。ARM64 と x64 のアプリのどちらにも読み込める)
function Get-NextypeImeArchitectures {
    if (Test-Arm64Windows) { return 'arm64', 'x86' }
    return 'x64', 'x86'
}

function Test-NextypeImeRegistered {
    return Test-Path -LiteralPath 'HKLM:\SOFTWARE\Microsoft\CTF\TIP\{41625C54-CE78-40D8-B935-D1198CED5F01}'
}

# DLL の登録 (InprocServer32) が 64 ビット・32 ビットの両方にあり、その DLL があるか。
# TIP のキーだけ残り、これが無いことがある (セキュリティソフトが登録を途中で止めたとき)
function Test-NextypeImeServer {
    foreach ($view in [Microsoft.Win32.RegistryView]::Registry64, [Microsoft.Win32.RegistryView]::Registry32) {
        $key = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, $view).OpenSubKey('SOFTWARE\Classes\CLSID\{41625C54-CE78-40D8-B935-D1198CED5F01}\InprocServer32')
        if (-not $key) { return $false }
        try { $dll = $key.GetValue('') }
        finally { $key.Dispose() }
        if (-not $dll -or -not (Test-Path -LiteralPath $dll)) { return $false }
    }
    return $true
}

# 登録時に限り、ユーザーが書き換えられる Source の Register-Tip.ps1 を動かす (SECURITY.md)。
# 登録を外すときは、昇格先で HKLM から Program Files を引き直す。
$NextypeImeElevatedCommand = {
    param([string]$Source, [string]$Mode)
    $ErrorActionPreference = 'Stop'
    try {
        if ($Mode -eq 'Unregister') {
            $programFiles = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, [Microsoft.Win32.RegistryView]::Registry64).OpenSubKey('SOFTWARE\Microsoft\Windows\CurrentVersion').GetValue('ProgramFilesDir')
            & (Join-Path $programFiles 'Nextype\tip\Register-Tip.ps1') -Unregister
        }
        elseif ($Mode -eq 'Register') {
            & (Join-Path $Source 'Register-Tip.ps1') -Source $Source
        }
        else { exit 1 }
        exit $LASTEXITCODE
    }
    catch {
        exit 1
    }
}

# 昇格した処理からは終了コードだけを受け取る。元のユーザーが書き換えられる TEMP に管理者として書かない。
# 'ok' / 'failed' / 'cancelled' (UAC で「いいえ」) を返す
function Invoke-Elevated([string]$Source, [string]$Mode) {
    $quote = { param([string]$text) "'" + $text.Replace("'", "''") + "'" }
    $command = "& { $NextypeImeElevatedCommand } $(& $quote $Source) $(& $quote $Mode)"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
    $all = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-EncodedCommand', $encoded)
    # PATH やユーザーの作業フォルダーには依存しない
    $system = [Environment]::SystemDirectory
    $powershell = Join-Path $system 'WindowsPowerShell\v1.0\powershell.exe'
    try {
        $process = Start-Process -FilePath $powershell -WorkingDirectory $system -ArgumentList $all -Verb RunAs -WindowStyle Hidden -Wait -PassThru
    }
    catch {
        # UAC で「いいえ」を選んだ
        return 'cancelled'
    }
    if ($process.ExitCode -eq 0) { return 'ok' }
    return 'failed'
}

# 一覧に Nextype だけを足す・外す (input.dll の InstallLayoutOrTip)。
# Get-WinUserLanguageList → Set-WinUserLanguageList で一覧ごと書き戻すと、ユーザーの言語の一覧に無い (TSF では有効な)
# ほかの IME (Google 日本語入力など) が無効にされる (HKCU の CTF\TIP に Enable=0 が書かれ、入れ直しても戻らない: #470)
function Invoke-InstallLayoutOrTip([switch]$Uninstall) {
    if (-not ('Meltype.InputDll' -as [type])) {
        Add-Type -Namespace Meltype -Name InputDll -MemberDefinition '[DllImport("input.dll", CharSet = CharSet.Unicode)] public static extern bool InstallLayoutOrTip(string psz, uint dwFlags);'
    }
    # ILOT_UNINSTALL = 1
    $flags = 0
    if ($Uninstall) { $flags = 1 }
    if (-not [Meltype.InputDll]::InstallLayoutOrTip($NextypeImeTip, $flags)) { throw 'InstallLayoutOrTip が失敗しました。' }
}

function Add-NextypeImeToLanguageList {
    Invoke-InstallLayoutOrTip
    # 既定の入力方式を自分で決めていなければ、Nextype にする (サインインし直したときも Nextype から始まるように)。
    # 自分で決めているときは変えない
    $override = Get-WinDefaultInputMethodOverride -ErrorAction SilentlyContinue
    if (-not "$($override | Out-String)".Trim()) { Set-WinDefaultInputMethodOverride -InputTip $NextypeImeTip }
}

function Remove-NextypeImeFromLanguageList {
    # 既定の入力方式が Nextype のままなら、決めていない状態に戻す
    $override = Get-WinDefaultInputMethodOverride -ErrorAction SilentlyContinue
    if ("$($override | Out-String)" -match '41625C54-CE78-40D8-B935-D1198CED5F01') { Set-WinDefaultInputMethodOverride }
    Invoke-InstallLayoutOrTip -Uninstall
}

# ファイルの SHA-256 (Get-FileHash は、ほかのシェルから起動した PowerShell では読み込めないことがあるので .NET で計算する)
function Get-Sha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($path))).Replace('-', '') }
    finally { $sha.Dispose() }
}

# 登録済みの DLL が、これから入れるものと同じか
function Test-NextypeImeCurrent([string]$Source) {
    if (-not (Test-NextypeImeRegistered)) { return $false }
    # 途中で止まった登録は、DLL が同じでも登録し直す
    if (-not (Test-NextypeImeServer)) { return $false }
    # 登録を外すときに使うスクリプト (Program Files に置いたもの) も同じか (DLL が同じでも、スクリプトを直したら置き直す)
    $installedScript = Join-Path $NextypeProgramFiles 'Nextype\tip\Register-Tip.ps1'
    $newScript = Join-Path $Source 'Register-Tip.ps1'
    if (-not (Test-Path -LiteralPath $installedScript) -or -not (Test-Path -LiteralPath $newScript)) { return $false }
    if ((Get-Sha256 $installedScript) -ne (Get-Sha256 $newScript)) { return $false }
    foreach ($arch in Get-NextypeImeArchitectures) {
        $installed = Join-Path $NextypeProgramFiles "Nextype\tip\$arch\MeltypeTip.dll"
        $new = Join-Path $Source "$arch\MeltypeTip.dll"
        if (-not (Test-Path -LiteralPath $installed) -or -not (Test-Path -LiteralPath $new)) { return $false }
        # 署名する前の中身のハッシュがあれば、それで比べる (署名した DLL は、中身が同じでも毎回違うファイルになる)
        $installedHash = Read-HashFile "$installed.sha256"
        $newHash = Read-HashFile "$new.sha256"
        # 新しい方にハッシュがあるのに、インストール先に無い: 前の登録が途中で失敗した (登録できてからハッシュを置くため)。登録し直す
        if ($newHash -and -not $installedHash) { return $false }
        if ($installedHash -and $newHash) {
            if ($installedHash -ne $newHash) { return $false }
            continue
        }
        if ((Get-Sha256 $installed) -ne (Get-Sha256 $new)) { return $false }
    }
    foreach ($arch in Get-NextypeImeArchitectures) {
        # stub がロードする impl (Register-Tip.ps1 が impl\<署名前のバイナリの SHA-256>\MeltypeTipImpl.dll に配置する)
        $implHash = Read-HashFile (Join-Path $Source "$arch\MeltypeTipImpl.dll.sha256")
        $folder = Join-Path $NextypeProgramFiles "Nextype\tip\$arch"
        if (-not $implHash -or $implHash -ne (Read-HashFile (Join-Path $folder 'MeltypeTipImpl.dll.sha256'))) { return $false }
        if (-not (Test-Path -LiteralPath (Join-Path $folder "impl\$implHash\MeltypeTipImpl.dll"))) { return $false }
    }
    return $true
}

# ハッシュのファイル (MeltypeTip.dll.sha256) の中身。無い・空なら $null
function Read-HashFile([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $text = "$(Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue)".Trim()
    if ($text) { return $text.ToUpperInvariant() }
    return $null
}


# UAC の前に、Nextype からの確認だと分かる説明を出す (ウィザードを出さない setup.exe・アンインストーラー: #970)。「OK」なら $true
function Confirm-NextypeElevation([string]$Text) {
    Add-Type -AssemblyName System.Windows.Forms
    # ウィンドウの無い PowerShell から出すので、ほかのウィンドウの後ろに隠れないよう最前面に出す (DefaultDesktopOnly)
    $answer = [System.Windows.Forms.MessageBox]::Show(
        "$Text`n`n次に「Windows PowerShell」の管理者権限の確認が出たら「はい」を選んでください。",
        'Nextype', 'OKCancel', 'Information', 'Button1', 'DefaultDesktopOnly')
    if ($answer -eq 'OK') { return $true }
    Write-Host '管理者権限の確認の前にキャンセルしました。'
    return $false
}

# -Explain: UAC の前に Confirm-NextypeElevation で説明を出す。「キャンセル」なら UAC を出さずに $false
function Install-NextypeIme([string]$Source, [switch]$Explain) {
    $register = Join-Path $Source 'Register-Tip.ps1'
    if (-not (Test-Path -LiteralPath $register)) { return $false }
    if (Test-NextypeImeCurrent $Source) {
        try { Add-NextypeImeToLanguageList } catch { }
        return $true
    }
    if ($Explain -and -not (Confirm-NextypeElevation 'Nextype のインストールで、Nextype IME を Windows に登録します。「キャンセル」なら登録しません。登録済みの Nextype IME を更新するときは、Nextype も更新せずに前の版のまま使います。')) {
        return $false
    }
    Write-Host 'Nextype IME (入力欄に直接入力) を Windows に登録します。'
    $result = Invoke-Elevated $Source 'Register'
    if ($result -ne 'ok') {
        Write-Host "Nextype IME を登録できませんでした ($result)。"
        return $false
    }
    try {
        Add-NextypeImeToLanguageList
    }
    catch {
        Write-Host "キーボードの一覧に Nextype を足せませんでした: $($_.Exception.Message)"
        Write-Host '「設定」→「時刻と言語」→「言語と地域」→ 日本語 の「…」→「言語のオプション」→「キーボードの追加」で Nextype を選んでください。'
    }
    Write-Host 'Nextype IME を登録しました。Win + Space で「Nextype」を選ぶと、入力欄に直接入力できます。'
    return $true
}

# このユーザーの言語の一覧からは必ず外す (管理者権限が要らない)。PC 全体の登録を外すのは UAC で断られたら残す (ほかのユーザーが使っていることもある)
function Uninstall-NextypeIme([switch]$Explain) {
    try { Remove-NextypeImeFromLanguageList } catch { }
    # 1.6.0 以前の Nextype が、登録を断った記録 (ImeDeclined) を置いていた
    Remove-Item -LiteralPath 'HKCU:\Software\Nextype' -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Test-NextypeImeRegistered)) { return $true }
    $register = Join-Path $NextypeProgramFiles 'Nextype\tip\Register-Tip.ps1'
    # Program Files 側のスクリプトが無くても、ユーザーのインストール先から昇格しては実行しない。
    if (-not (Test-Path -LiteralPath $register -PathType Leaf)) {
        Write-Host 'Program Files に登録解除用のスクリプトがないため、PC 全体の登録を残します。'
        return $false
    }
    if ($Explain -and -not (Confirm-NextypeElevation 'Nextype のアンインストールで、Nextype IME の登録を Windows から外します。「キャンセル」なら登録を残します (同じ PC のほかのユーザーは、そのまま Nextype IME を使えます)。')) {
        return $false
    }
    Write-Host 'Nextype IME の登録を外します。'
    return (Invoke-Elevated '' 'Unregister') -eq 'ok'
}
