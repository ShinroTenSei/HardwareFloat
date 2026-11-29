param([string]$InnoCompiler = 'D:\Program Files\Inno Setup 6\ISCC.exe')

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) {
    throw 'Pass the path to Inno Setup 6.7 or newer using -InnoCompiler.'
}
& (Join-Path $PSScriptRoot 'Build.ps1')

$payload = Join-Path $PSScriptRoot 'installer'
New-Item -ItemType Directory -Force -Path $payload | Out-Null
$driver = Join-Path $payload 'PawnIO_setup.exe'
$expected = '1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032'
if (-not (Test-Path -LiteralPath $driver -PathType Leaf) -or
    (Get-FileHash -LiteralPath $driver -Algorithm SHA256).Hash -ne $expected) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -OutFile $driver `
        -Uri 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe'
}
if ((Get-FileHash -LiteralPath $driver -Algorithm SHA256).Hash -ne $expected -or
    (Get-AuthenticodeSignature -LiteralPath $driver).Status -ne 'Valid') {
    throw 'PawnIO installer verification failed.'
}

$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim()
& $InnoCompiler '/Qp' "/DAppVersion=$version" (Join-Path $PSScriptRoot 'HardwareFloat.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed ($LASTEXITCODE)." }
