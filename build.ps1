$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outExe = Join-Path $root 'RedragonM917Pro.exe'

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll'
)

$icoPath = 'C:\Program Files (x86)\Redragon M917-PRO\appico.ico'
if (Test-Path $icoPath) {
    $argsList += "/win32icon:$icoPath"
}

$argsList += @(
    (Join-Path $root 'Program.cs'),
    (Join-Path $root 'HidMouse.cs'),
    (Join-Path $root 'AppSettings.cs'),
    (Join-Path $root 'TrayIconRenderer.cs'),
    (Join-Path $root 'MainForm.cs')
)

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built successfully: $outExe"
Get-Item $outExe | Select-Object FullName, Length, LastWriteTime
