[CmdletBinding()]
param([string] $OutputDirectory = (Join-Path $PSScriptRoot 'build'))

$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework C# compiler could not be found.'
}
if (-not (Test-Path -LiteralPath $framework -PathType Container)) {
    throw 'The .NET Framework 4.7.2 targeting pack could not be found.'
}

$desktop = Join-Path $PSScriptRoot 'Desktop'
$outputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$executable = Join-Path $outputDirectory 'DayClock.exe'
$layout = Join-Path $desktop 'MainWindow.xaml'
$icon = Join-Path $desktop 'DayClock.ico'
$sources = @(Get-ChildItem -LiteralPath $desktop -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)

$assemblies = @(
    'mscorlib.dll'
    'System.dll'
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Windows.Forms.dll'
    'System.Xml.dll'
    'System.Xaml.dll'
    'System.Web.Extensions.dll'
    'WindowsBase.dll'
    'PresentationCore.dll'
    'PresentationFramework.dll'
)
$references = foreach ($assembly in $assemblies) {
    '/reference:' + (Join-Path $framework $assembly)
}
$compilerArguments = @(
    '/nologo'
    '/noconfig'
    '/nostdlib+'
    '/langversion:5'
    '/codepage:65001'
    '/target:winexe'
    '/platform:x64'
    '/optimize+'
    '/main:DayClock.Program'
    "/out:$executable"
    "/resource:$layout,DayClock.MainWindow.xaml"
    "/resource:$icon,DayClock.Icon.ico"
    "/win32icon:$icon"
) + $references + $sources

[void][IO.Directory]::CreateDirectory($outputDirectory)
& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "DayClock build failed with exit code $LASTEXITCODE."
}

Write-Output $executable
