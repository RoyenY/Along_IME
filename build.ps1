param([string]$OutputPath = 'LotusKeyboard.exe')

$ErrorActionPreference = 'Stop'
$framework = if ([Environment]::Is64BitOperatingSystem) { 'Framework64' } else { 'Framework' }
$compiler = Join-Path $env:WINDIR "Microsoft.NET\$framework\v4.0.30319\csc.exe"
$wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework C# compiler is required. Use Windows 10 or 11 with .NET Framework 4.8 enabled.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $sources = @('Program.cs', 'KeyboardWindow.cs', 'Pinyin.cs', 'WindowsInput.cs', 'PhysicalKeyboard.cs', 'FoxAnimation.cs', 'PreeditWindow.cs', 'KeyboardPreferences.cs', 'SettingsWindow.cs')
    & $compiler /nologo /codepage:65001 /target:winexe /optimize+ /warn:4 `
        "/out:$OutputPath" /win32manifest:LotusKeyboard.manifest `
        /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
        "/reference:$wpf\UIAutomationClient.dll" "/reference:$wpf\UIAutomationTypes.dll" "/reference:$wpf\WindowsBase.dll" `
        /resource:data/rime-ice-8105.dict.yaml,Characters /resource:data/phrases.tsv,Phrases `
        /resource:data/rime-ice-base.dict.yaml.gz,Vocabulary `
        /resource:data/tibetan-fox-yawn.png,TibetanFox /resource:data/tibetan-fox-closed.png,TibetanFoxClosed @sources
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
    Get-Item -LiteralPath $OutputPath
}
finally {
    Pop-Location
}
