[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $errors = [System.Collections.Generic.List[string]]::new()
    function Require-File([string]$Path) {
        if (-not (Test-Path $Path -PathType Leaf)) { $errors.Add("Missing required file: $Path") }
    }

    @(
        'WinKero.slnx','global.json','Directory.Build.props','Directory.Packages.props',
        'CANONICAL-SPEC.md','README.md','BUILD.md','DEPENDENCIES.md','THIRD_PARTY_NOTICES.md','TEST-REPORT.md','docs/spec-coverage.md','LICENSE',
        'src/WinKero.App/WinKero.App.csproj','src/WinKero.Core/WinKero.Core.csproj',
        'src/WinKero.Terminal.Native/WinKero.Terminal.Native.csproj',
        'src/WinKero.ProcessHost/WinKero.ProcessHost.csproj','src/WinKero.ElevatedHost/WinKero.ElevatedHost.csproj',
        'tests/WinKero.Core.Tests/WinKero.Core.Tests.csproj','tests/WinKero.IntegrationTests/WinKero.IntegrationTests.csproj',
        'tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj',
        'src/WinKero.App/DesignSystem/WinKeroDesignSystem.xaml',
        'src/WinKero.App/DesignSystem/LegacyV011.xaml'
    ) | ForEach-Object { Require-File $_ }

    [xml]$packages = Get-Content Directory.Packages.props -Raw
    $pins = @{}
    foreach ($item in $packages.Project.ItemGroup.PackageVersion) { $pins[$item.Include] = $item.Version }
    $expectedPins = @{
        'Microsoft.WindowsAppSDK' = '2.4.0'
        'Microsoft.Windows.SDK.BuildTools' = '10.0.28000.2526'
        'Microsoft.Windows.Console.ConPTY' = '1.25.260710002-preview'
        'EasyWindowsTerminalControl.WinUI' = '1.0.20-beta.1'
    }
    foreach ($name in $expectedPins.Keys) {
        if ($pins[$name] -ne $expectedPins[$name]) { $errors.Add("Unexpected package pin for ${name}: '$($pins[$name])'") }
    }

    $global = Get-Content global.json -Raw | ConvertFrom-Json
    if ($global.sdk.version -ne '11.0.100-preview.7.26381.103') { $errors.Add("Unexpected .NET SDK pin: $($global.sdk.version)") }

    $sourceFiles = Get-ChildItem src,tests -Recurse -File | Where-Object { $_.Extension -in '.cs','.xaml','.csproj' }
    $forbidden = @(
        '(?i)\bxterm\.js\b',
        '(?i)\bGhostty backend\b',
        '(?i)\bAlacritty backend\b',
        '(?i)\bCheck for Updates\b',
        '(?i)\bAI automation\b',
        '(?i)\bagent lifecycle\b'
    )
    foreach ($file in $sourceFiles) {
        $text = Get-Content $file.FullName -Raw
        foreach ($pattern in $forbidden) {
            if ($text -match $pattern) { $errors.Add("Forbidden scope marker '$pattern' found in $($file.FullName)") }
        }
        if ($text -match '(?i)\b(TODO|FIXME|TBD)\b') { $errors.Add("Unresolved implementation marker found in $($file.FullName)") }
    }

    $mainWindowXaml = Get-Content 'src/WinKero.App/MainWindow.xaml' -Raw
    $appXaml = Get-Content 'src/WinKero.App/App.xaml' -Raw
    if ($mainWindowXaml -match 'CompactIconButtonStyle|SidebarHeaderStyle|QuietCaptionStyle') {
        $errors.Add('MainWindow still references pre-design-system shell style keys.')
    }
    if ($appXaml -match 'x:Key="CompactIconButtonStyle"|x:Key="SidebarHeaderStyle"|x:Key="QuietCaptionStyle"') {
        $errors.Add('App.xaml still defines pre-design-system shell style keys.')
    }

    $designSystemXaml = Get-Content 'src/WinKero.App/DesignSystem/WinKeroDesignSystem.xaml' -Raw
    $legacyDensityXaml = Get-Content 'src/WinKero.App/DesignSystem/LegacyV011.xaml' -Raw
    if (($designSystemXaml + $legacyDensityXaml) -match 'BasedOn="\{StaticResource SplitButtonStyle\}"') {
        $errors.Add('SplitButton styles must not use the non-public SplitButtonStyle resource key; WinUI SplitButton receives its default style from control metadata.')
    }

    $solutionText = Get-Content WinKero.slnx -Raw
    [regex]::Matches($solutionText, 'Project Path="([^"]+)"') | ForEach-Object {
        $path = $_.Groups[1].Value
        if (-not (Test-Path $path -PathType Leaf)) { $errors.Add("Solution references missing project: $path") }
    }

    [xml](Get-Content src/WinKero.App/WinKero.App.csproj -Raw) | Out-Null
    [xml](Get-Content src/WinKero.Terminal.Native/WinKero.Terminal.Native.csproj -Raw) | Out-Null
    [xml](Get-Content tests/WinKero.SmokeTests/WinKero.SmokeTests.csproj -Raw) | Out-Null

    if ($errors.Count -gt 0) {
        $errors | ForEach-Object { Write-Error $_ }
        throw "Static audit failed with $($errors.Count) issue(s)."
    }
    Write-Host 'WinKero static audit passed.' -ForegroundColor Green
} finally { Pop-Location }
