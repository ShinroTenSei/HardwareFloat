$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$source = Join-Path $PSScriptRoot 'source'
$dependencyDirectory = Join-Path $PSScriptRoot 'lib'
$library = Join-Path $dependencyDirectory 'LibreHardwareMonitorLib.dll'
$output = Join-Path $PSScriptRoot 'HardwareFloat.exe'
$manifest = Join-Path $source 'HardwareFloat.manifest'
$trayIcon = Join-Path $PSScriptRoot 'assets\hardwarefloat-tray.ico'
$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION must use a major.minor.patch version.' }

if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw '.NET Framework C# compiler was not found.' }

$dependencies = @('LibreHardwareMonitorLib','BlackSharp.Core','DiskInfoToolkit','HidSharp','RAMSPDToolkit-NDD',
    'System.Memory','System.Buffers','System.Numerics.Vectors','System.Runtime.CompilerServices.Unsafe',
    'System.Threading.AccessControl') | ForEach-Object { "${_}.dll" }
$missing = $dependencies | Where-Object { -not (Test-Path -LiteralPath (Join-Path $dependencyDirectory $_) -PathType Leaf) }
if ($missing) {
    $archive = [IO.Path]::GetTempFileName()
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $uri = 'https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip'
        Invoke-WebRequest -Uri $uri -UseBasicParsing -TimeoutSec 60 -OutFile $archive
        $expected = '086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001'
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
            throw 'LibreHardwareMonitor release checksum mismatch.'
        }
        New-Item -ItemType Directory -Path $dependencyDirectory -Force | Out-Null
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($archive)
        try {
            foreach ($dependency in $dependencies) {
                $entry = $zip.GetEntry($dependency)
                if ($null -eq $entry) { throw "Missing release file $dependency" }
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $dependencyDirectory $dependency), $true)
            }
        } finally { $zip.Dispose() }
    } finally { Remove-Item -LiteralPath $archive -Force }
}

$versionSource = Join-Path ([IO.Path]::GetTempPath()) ('HardwareFloat-' + [Guid]::NewGuid() + '.cs')
try {
    @"
using System.Reflection;
[assembly: AssemblyTitle("HardwareFloat")]
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$version")]
"@ | Set-Content -LiteralPath $versionSource -Encoding Ascii
    $arguments = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
        "/win32manifest:$manifest", "/resource:$trayIcon,HardwareFloat.Tray.ico", "/out:$output", "/reference:$library", '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll', (Join-Path $source 'HardwareFloat.cs'), (Join-Path $source 'HardwareSampler.cs'), $versionSource)
    & $compiler @arguments
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }
} finally { Remove-Item -LiteralPath $versionSource -Force -ErrorAction SilentlyContinue }
