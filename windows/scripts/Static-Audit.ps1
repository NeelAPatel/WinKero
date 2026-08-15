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
        'src/WinKero.App/DesignSystem/LegacyV011.xaml',
        'src/WinKero.App/DesignSystem/WinKeroUi.cs',
        'src/WinKero.App/Panels/RightPanelHostPage.xaml',
        'src/WinKero.App/Panels/RightPanelHostPage.xaml.cs',
        'docs/design/native-winui-reference.md',
        'docs/design/checkpoint-2-native-composition.md'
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

    $standardIconStyle = [regex]::Match($designSystemXaml, '<Style x:Key="WinKeroShellIconButtonStyle"[\s\S]*?</Style>|<Style x:Key="WinKeroShellIconButtonStyle"[\s\S]*?/>').Value
    if ($standardIconStyle -match 'MinWidth|MinHeight|Padding') {
        $errors.Add('Default/Compact shell icon buttons must use native WinUI dimensions; dimensional overrides belong only in Legacy.')
    }

    $mainWindowCs = Get-Content 'src/WinKero.App/MainWindow.xaml.cs' -Raw
    $paneWorkspaceCs = Get-Content 'src/WinKero.App/Controls/PaneWorkspaceControl.cs' -Raw
    $infoPanelCs = Get-Content 'src/WinKero.App/Panels/InfoPanel.cs' -Raw
    $filesPanelCs = Get-Content 'src/WinKero.App/Panels/FilesPanel.cs' -Raw
    $gitPanelCs = Get-Content 'src/WinKero.App/Panels/GitPanel.cs' -Raw

    if ($mainWindowXaml -notmatch '<TitleBar x:Name="NativeTitleBar"') {
        $errors.Add('Default/Compact main shell must use the native WinUI TitleBar control.')
    }
    if ($mainWindowXaml -notmatch '<Frame x:Name="RightPanelFrame"') {
        $errors.Add('Right sidebar SelectorBar must host content through a Frame.')
    }
    if ($mainWindowXaml -match 'WinKeroShellSessionStripHeight|WinKeroShellStatusStripHeight') {
        $errors.Add('Standard shell must not restore fixed session/status row heights.')
    }
    if ($mainWindowXaml -notmatch '<TabView.TabStripFooter>') {
        $errors.Add('New-session SplitButton must be composed through TabView.TabStripFooter.')
    }
    if ($mainWindowCs -notmatch 'SlideNavigationTransitionInfo' -or $mainWindowCs -notmatch 'SlideNavigationTransitionEffect.FromRight' -or $mainWindowCs -notmatch 'SlideNavigationTransitionEffect.FromLeft') {
        $errors.Add('SelectorBar navigation must use directional SlideNavigationTransitionInfo transitions.')
    }
    if ([regex]::IsMatch($paneWorkspaceCs, 'new DropDownButton \{[^\r\n]*MinWidth = 28') -or [regex]::IsMatch($paneWorkspaceCs, 'new DropDownButton \{[^\r\n]*MinHeight = 26')) {
        $errors.Add('Pane header DropDownButtons still embed legacy dimensions directly in standard-mode construction.')
    }
    if ([regex]::IsMatch($infoPanelCs, 'new DropDownButton \{[^\r\n]*MinWidth = 25') -or $infoPanelCs -match 'FontSize = (9|10|11)') {
        $errors.Add('Info panel still contains standard-mode micro typography or tiny DropDownButton dimensions.')
    }
    if ([regex]::IsMatch($gitPanelCs, 'new Button \{[^\r\n]*MinWidth = 28') -or $gitPanelCs -match 'FontSize = (9|10|11)') {
        $errors.Add('Git panel still contains direct tiny button dimensions or micro typography.')
    }
    if ([regex]::IsMatch($filesPanelCs, 'new Button \{[^\r\n]*MinWidth = 28') -or $filesPanelCs -match 'FontSize = 11') {
        $errors.Add('Files panel still contains direct tiny toolbar dimensions or raw filename typography.')
    }

    $mainWindowCs = Get-Content 'src/WinKero.App/MainWindow.xaml.cs' -Raw

    if ($mainWindowCs -match 'RightPanelFrameContent|InfoRightPanelPage|FilesRightPanelPage|GitRightPanelPage') {
        $errors.Add('Right-panel Frame navigation must not pass live FrameworkElement wrappers through the WinRT navigation parameter.')
    }

    if ($mainWindowCs -notmatch '_rightPanelNavigationReady' -or
        $mainWindowCs -notmatch 'typeof\(RightPanelHostPage\)' -or
        $mainWindowCs -notmatch 'RightPanelNavigationRegistry\.Register') {
        $errors.Add('Right-panel Frame navigation must be deferred until Loaded and use the XAML-backed RightPanelHostPage token registry.')
    }

    if ($mainWindowCs -notmatch 'SlideNavigationTransitionEffect\.FromRight' -or
        $mainWindowCs -notmatch 'SlideNavigationTransitionEffect\.FromLeft') {
        $errors.Add('SelectorBar navigation must preserve directional slide transitions.')
    }

    $rightPanelHostPage = Get-Content 'src/WinKero.App/Panels/RightPanelHostPage.xaml.cs' -Raw

    if ($rightPanelHostPage -notmatch 'InitializeComponent\(\)' -or
        $rightPanelHostPage -notmatch 'RightPanelNavigationRegistry' -or
        $rightPanelHostPage -notmatch 'ConcurrentDictionary<string, FrameworkElement>') {
        $errors.Add('RightPanelHostPage must remain XAML-backed and pass only a registry token through Frame.Navigate.')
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
