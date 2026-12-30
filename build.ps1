# Build with the .NET Framework compiler bundled with Windows.
[CmdletBinding()]
param([switch]$Test, [switch]$Package)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'This build requires 64-bit Windows with .NET Framework 4.8.'
}
function Invoke-OrbCompiler {
    & $compiler /nologo /platform:x64 /warnaserror /optimize+ /codepage:65001 @args
    if ($LASTEXITCODE -ne 0) { throw "C# compiler failed ($LASTEXITCODE)." }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $null = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'dist'))
    $wpf = 'PresentationCore','PresentationFramework','WindowsBase','UIAutomationClient','UIAutomationTypes' |
        ForEach-Object { "/r:$framework\WPF\$_.dll" }
    $display = @('/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        'src\Version.cs','src\Usage.cs','src\OrbLink.cs','src\Pet.cs','src\Orb.cs','/resource:src\Orb.xaml,Orb.xaml')
    Invoke-OrbCompiler /target:winexe /main:Orb /out:dist\CodexOrb.exe /win32icon:docs\orb.ico @wpf @display
    Invoke-OrbCompiler /target:winexe /out:dist\OrbLink.exe /win32icon:docs\orb.ico src\Version.cs src\OrbLink.cs

    if ($Test -or $Package) {
        Invoke-OrbCompiler /target:exe /main:Tests /out:dist\Tests.exe @wpf @display tests\Tests.cs
        & "$PSScriptRoot\dist\Tests.exe"
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
    if ($Package) {
        $version = [version](Get-Item -LiteralPath dist\CodexOrb.exe).VersionInfo.FileVersion
        $zip = 'CodexOrb-v' + $version.ToString(3) + '-windows-x64.zip'
        Compress-Archive -LiteralPath 'dist\CodexOrb.exe','dist\OrbLink.exe','docs\QuickStart.txt' -DestinationPath "dist\$zip" -Force
        $hash = (Get-FileHash -LiteralPath "dist\$zip" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $zip" | Set-Content -LiteralPath "dist\$zip.sha256" -Encoding ASCII
        Write-Output "Created dist\$zip ($hash)"
    }
} finally {
    Pop-Location
}
