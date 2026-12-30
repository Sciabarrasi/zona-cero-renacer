<#
Comprueba el proyecto: compila, pasa los tests y arranca el juego sin ventana.
  .\verify.ps1            comprobación normal
  .\verify.ps1 -Export    además exporta el ejecutable de Windows y lo prueba
Si Godot no se encuentra solo, indica su ruta en la variable de entorno GODOT.
#>
param([switch]$Export)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

function Find-Godot {
    if ($env:GODOT) { return $env:GODOT }
    $package = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" -Directory -Filter 'GodotEngine.GodotEngine.Mono_*' -ErrorAction SilentlyContinue
    $exe = $package | Get-ChildItem -Recurse -Filter 'Godot_v4.8*_console.exe' | Select-Object -First 1
    if (-not $exe) { throw 'No encuentro Godot 4.8 .NET. Instálalo con: winget install GodotEngine.GodotEngine.Mono' }
    return $exe.FullName
}

function Invoke-Step([string]$Name, [scriptblock]$Action) {
    Write-Host "== $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "Ha fallado: $Name" }
}

# Un proceso del juego acaba con código 0 aunque haya escrito errores: hay que leer su salida.
function Invoke-Game([string]$Name, [string]$Exe, [string[]]$Arguments, [string]$Expected) {
    Write-Host "== $Name" -ForegroundColor Cyan
    $log = New-TemporaryFile
    $errors = New-TemporaryFile
    $process = Start-Process $Exe -ArgumentList $Arguments -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError $errors
    $null = $process.Handle
    if (-not $process.WaitForExit(180000)) { $process.Kill(); throw "No ha terminado a tiempo: $Name" }
    $output = @(Get-Content $log) + @(Get-Content $errors)
    Remove-Item $log, $errors
    $bad = $output | Where-Object { $_ -match 'ERROR|Exception' }
    if ($process.ExitCode -ne 0 -or $bad -or ($Expected -and -not ($output -match $Expected))) {
        $output | Write-Host
        throw "Ha fallado: $Name"
    }
    if ($Expected) { $output | Where-Object { $_ -match $Expected } | Write-Host }
}

$godot = Find-Godot
Invoke-Step 'Compilar' { dotnet build ZonaCero.sln --nologo -v q }
# Optimizados tardan la cuarta parte.
Invoke-Step 'Compilar los tests' { dotnet build tests/ZonaCero.Sim.Tests -c Release --nologo -v q }
# Los tests no dependen de Godot: corren a la vez que la partida de prueba.
$testLog = New-TemporaryFile
$tests = Start-Process dotnet -ArgumentList 'test', 'tests/ZonaCero.Sim.Tests', '-c', 'Release', '--nologo', '--no-build', '-v', 'q' -NoNewWindow -PassThru -RedirectStandardOutput $testLog
$null = $tests.Handle
Invoke-Game 'Importar recursos' $godot @('--headless', '--path', 'game', '--import') ''
Invoke-Game 'Partida de prueba en Godot' $godot @('--headless', '--path', 'game', '--', '--smoke') 'SMOKE_OK'

if ($Export) {
    New-Item -ItemType Directory -Force build\windows | Out-Null
    Invoke-Game 'Exportar para Windows' $godot @('--headless', '--path', 'game', '--export-release', 'Windows') ''
    Invoke-Game 'Partida de prueba con el ejecutable' "$PSScriptRoot\build\windows\ZonaCeroRenacer.exe" @('--headless', '--', '--smoke') 'SMOKE_OK'
    Write-Host 'Ejecutable: build\windows\ZonaCeroRenacer.exe'
}

Write-Host '== Tests' -ForegroundColor Cyan
$tests.WaitForExit()
Get-Content $testLog -Encoding UTF8 | Write-Host
Remove-Item $testLog
if ($tests.ExitCode -ne 0) { throw 'Han fallado los tests' }
Write-Host 'Todo correcto.' -ForegroundColor Green
