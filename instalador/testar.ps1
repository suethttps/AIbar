# Instala, atualiza com o app aberto e desinstala, conferindo cada etapa.
# Feito para a maquina do GitHub Actions: no seu PC ele remove o AIBar instalado.
$ErrorActionPreference = 'Stop'
$setup = "$PSScriptRoot\saida\AIBar-Setup.exe"
$pasta = "$env:LOCALAPPDATA\Programs\AIBar"
$exe = "$pasta\AIBar.exe"
$atalho = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\AIBar.lnk"

function Invoke-Passo($arquivo, $opcoes) {
    $p = Start-Process $arquivo -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') + $opcoes) -PassThru
    if (-not $p.WaitForExit(90000)) { throw "$arquivo demorou demais" }
    if ($p.ExitCode -ne 0) { throw "$arquivo saiu com codigo $($p.ExitCode)" }
}
function Get-Inicio { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').AIBar }
function Assert-Que($ok, $texto) { if (-not $ok) { throw "FALHOU: $texto" }; "ok: $texto" }
function Open-App {
    $p = Start-Process $exe -PassThru
    Start-Sleep 5
    Assert-Que (-not $p.HasExited) 'o app abre e continua aberto'
}

Invoke-Passo $setup @('/TASKS=iniciar')
Assert-Que (Test-Path $exe) 'instalou o programa'
Assert-Que (Test-Path $atalho) 'criou o atalho no menu Iniciar'
Assert-Que ((Get-Inicio) -eq "`"$exe`"") 'ligou o inicio com o Windows'
Open-App

Invoke-Passo $setup @('/TASKS=')
Assert-Que (-not (Get-Process AIBar -ErrorAction SilentlyContinue)) 'a atualizacao fechou o app aberto'
Assert-Que (Test-Path $exe) 'o programa continua instalado'
Assert-Que (-not (Get-Inicio)) 'desmarcar a opcao desliga o inicio com o Windows'
Open-App

Invoke-Passo "$pasta\unins000.exe" @()
foreach ($i in 1..40) { if (-not (Test-Path $pasta)) { break }; Start-Sleep -Milliseconds 500 }
Assert-Que (-not (Test-Path $pasta)) 'desinstalou tudo'
Assert-Que (-not (Test-Path $atalho)) 'removeu o atalho'
Assert-Que (-not (Get-Process AIBar -ErrorAction SilentlyContinue)) 'a desinstalacao fechou o app'
