[CmdletBinding()]
param(
    [ValidateSet('Auto','Patch','Apk','None')][string]$Mode = 'Auto',
    [ValidateSet('Quick','Full')][string]$Verification = 'Quick',
    [string]$UnityPath = 'D:\UnityEditors\6000.3.8f1\Editor\Unity.exe',
    [string]$TestFilter,
    [switch]$AotReviewed,
    [switch]$PlanOnly,
    [switch]$Run,
    [string]$ExpectedSource
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root

function Invoke-Git {
    & git @args
    if ($LASTEXITCODE -ne 0) { throw "git failed: $($args -join ' ')" }
}

function Test-GeneratedSettingsChange([string]$path, [string]$from = 'HEAD', [string]$to = '') {
    if ($path -notin @('Assets/AddressableAssetsData/AddressableAssetSettings.asset','ProjectSettings/ProjectSettings.asset')) { return $false }
    $arguments = @('diff','--ignore-space-at-eol','--unified=0',$from)
    if ($to) { $arguments += $to }
    $arguments += @('--',$path)
    $lines = @(Invoke-Git @arguments | Where-Object { $_ -match '^[+-]' -and $_ -notmatch '^(\+\+\+|---)' })
    if ($lines.Count -eq 0) { return $true }
    return $path -eq 'Assets/AddressableAssetsData/AddressableAssetSettings.asset' -and $lines.Count -eq 2 -and
        $lines[0] -cmatch '^-[ ]+Hash: [0-9a-f]{32}$' -and $lines[1] -cmatch '^\+[ ]+Hash: [0-9a-f]{32}$'
}

function Test-StudioTextureAdditions([string]$path, [string]$from, [string]$to) {
    # Allow only complete new PNG entries from RemoteUiAssetSetup. Group settings,
    # removals and changes to existing addresses still require base review.
    $lines = @(Invoke-Git diff --unified=0 $from $to -- $path |
        Where-Object { $_ -match '^[+-]' -and $_ -notmatch '^(\+\+\+|---)' })
    if (!$lines.Count -or $lines.Count % 5) { return $false }
    for ($i = 0; $i -lt $lines.Count; $i += 5) {
        if ($lines[$i] -cnotmatch '^\+  - m_GUID: ([a-f0-9]{32})$') { return $false }
        $guid = $Matches[1]
        if ($lines[$i+1] -cnotmatch '^\+    m_Address: ui/studio/([a-z0-9_-]+)$') { return $false }
        $png = "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/$($Matches[1]).png"
        if ($lines[$i+2] -cne '+    m_ReadOnly: 0' -or
            $lines[$i+3] -cne '+    m_SerializedLabels: []' -or
            $lines[$i+4] -cne '+    FlaggedDuringContentUpdateRestriction: 0') { return $false }
        if (!(Invoke-Git ls-tree --name-only $to -- $png)) { return $false }
        if ((Invoke-Git show "${to}:$png.meta") -cnotcontains "guid: $guid") { return $false }
    }
    return $true
}

function Get-ChangeKind([string]$path) {
    if ($path -ceq 'Assets/AddressableAssetsData/AssetGroups/ProjectW Remote UI.asset' -and
        (Test-StudioTextureAdditions $path $base $source)) { return 'Patch' }
    if ($path -match '^Assets/MilestonePrototype/(Runtime/|RemoteAssets/|Resources/task-system\.json(\.meta)?$)') { return 'Patch' }
    if ($path -match '^Assets/(Specification/|MilestonePrototype/Tests/)') { return 'None' }
    if ($path -match '^(Assets/|Packages/|ProjectSettings/)') { return 'Apk' }
    return 'None'
}

if ((Invoke-Git branch --show-current) -ne 'ai-integration') { throw 'Use ai-integration.' }
if (Invoke-Git status --porcelain --untracked-files=no) { throw 'Commit the intended source changes before deploying.' }
$source = Invoke-Git rev-parse HEAD
if ($ExpectedSource -and $source -ne $ExpectedSource) { throw 'Source changed after the deployment was triggered.' }
$base = Invoke-Git log -1 --format=%H -- APK/ProjectW-HybridCLR.apk
$channel = Invoke-Git log -1 --format=%H -- PatchChannels/dev.json
if (!$base -or !$channel) { throw 'Cannot locate APK and patch deployment baselines.' }
$baseChanges = @(Invoke-Git diff --name-only --no-renames $base $source | Where-Object { (Get-ChangeKind $_) -eq 'Apk' -and !(Test-GeneratedSettingsChange $_ $base $source) })
$patchBaseline = $channel
if ((Invoke-Git log -1 --format=%H -- APK/ProjectW-HybridCLR.apk PatchChannels/dev.json) -eq $base) { $patchBaseline = $base }
$patchChanges = @(Invoke-Git diff --name-only --no-renames $patchBaseline $source | Where-Object { (Get-ChangeKind $_) -eq 'Patch' })
$selected = $Mode
if ($Mode -eq 'Auto') {
    $selected = if ($baseChanges.Count) { 'Apk' } elseif ($patchChanges.Count) { 'Patch' } else { 'None' }
}
Write-Host "Source: $source | Deployment: $selected | Verification: $Verification"
$baseChanges | ForEach-Object { Write-Host "APK: $_" }
$patchChanges | ForEach-Object { Write-Host "Patch: $_" }
if ($PlanOnly) { return }
if ($selected -eq 'Patch' -and ($baseChanges.Count -or !$AotReviewed)) { throw 'Patch requires a compatible base and -AotReviewed after auditing the change.' }
if ($selected -eq 'Apk' -and $baseChanges.Count) {
    $versionPath = 'Assets/Scripts/Bootstrap/PatchBootstrapper.cs'
    $previousVersion = [regex]::Match((Invoke-Git show "${base}:$versionPath" | Out-String), 'BaseVersion\s*=\s*(\d+)').Groups[1].Value
    $currentVersion = [regex]::Match((Get-Content -Raw $versionPath), 'BaseVersion\s*=\s*(\d+)').Groups[1].Value
    if (!$previousVersion -or !$currentVersion -or [int]$currentVersion -le [int]$previousVersion) { throw 'Increment BaseVersion before building a changed fixed layer.' }
}
if ($selected -ne 'None' -and !(Test-Path -LiteralPath $UnityPath)) { throw "Unity not found: $UnityPath" }
if ($selected -ne 'None' -and !(Test-Path -LiteralPath 'tools/Publish-DevPatch.local.ps1')) { throw 'Local patch publisher missing.' }

New-Item -ItemType Directory -Force -Path Logs | Out-Null
if (!$Run) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $log = Join-Path $root "Logs/Deploy-$stamp.log"
    $arguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"' + $PSCommandPath + '"'),'-Run','-Mode',$selected,'-Verification',$Verification,'-UnityPath',('"' + $UnityPath + '"'),'-ExpectedSource',$source)
    if ($AotReviewed) { $arguments += '-AotReviewed' }
    if ($TestFilter) { $arguments += @('-TestFilter', ('"' + $TestFilter + '"')) }
    $powerShellPath = (Get-Process -Id $PID).Path
    if (!$powerShellPath) { throw 'Cannot locate the current PowerShell host.' }
    $process = Start-Process -FilePath $powerShellPath -ArgumentList $arguments -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.error" -PassThru
    Write-Host "Deployment launched. PID: $($process.Id). Log: $log"
    return
}

$lock = [IO.File]::Open((Join-Path $root 'Logs/Deploy.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
try {
    function Invoke-Unity([string[]]$arguments, [string]$log) {
        $process = Start-Process -FilePath $UnityPath -ArgumentList (@('-batchmode','-projectPath',('"' + $root + '"')) + $arguments + @('-logFile',('"' + $log + '"'))) -WindowStyle Hidden -Wait -PassThru
        if ($process.ExitCode -ne 0) { throw "Unity failed ($($process.ExitCode)): $log" }
    }
    function Assert-Source {
        if ((Invoke-Git rev-parse HEAD) -ne $source) { throw 'Source HEAD changed during deployment.' }
        $allowed = '^.. (APK/ProjectW-HybridCLR\.apk|PatchChannels/dev\.json)$'
        if ($selected -eq 'Apk') { $allowed = '^.. (APK/ProjectW-HybridCLR\.apk|PatchChannels/dev\.json|Assets/HybridCLRGenerate/(AOTGenericReferences\.cs|link\.xml))$' }
        $unexpected = @(Invoke-Git status --porcelain --untracked-files=no | Where-Object {
            $_ -notmatch $allowed -and !(Test-GeneratedSettingsChange $_.Substring(3))
        })
        if ($unexpected.Count) { throw "Tracked changes during deployment: $($unexpected -join ', ')" }
    }
    Invoke-Git push origin ai-integration
    if ($selected -eq 'None') { Write-Host 'Source pushed. No build required.'; return }
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    if ($Verification -eq 'Full' -or $TestFilter) {
        $results = Join-Path $root "Logs/Deploy-Tests-$stamp.xml"
        $testArguments = @('-runTests','-testPlatform','EditMode','-testResults',('"' + $results + '"'))
        if ($TestFilter) { $testArguments += @('-testFilter', ('"' + $TestFilter + '"')) }
        Invoke-Unity $testArguments (Join-Path $root "Logs/Deploy-Tests-$stamp.log")
        if (!(Test-Path $results) -or ([xml](Get-Content -Raw $results)).'test-run'.result -ne 'Passed') { throw 'EditMode tests failed.' }
    }
    if ($selected -eq 'Apk') {
        Invoke-Unity @('-executeMethod','ProjectW.MilestonePrototype.Editor.HybridClrPocBuilder.BuildBaseApkFromCommandLine','-quit') (Join-Path $root "Logs/Deploy-Apk-$stamp.log")
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $root 'APK/ProjectW-HybridCLR.apk'))
        try {
            foreach ($name in @('ProjectW.HotUpdate.dll.bytes','mscorlib.dll.bytes','System.dll.bytes','System.Core.dll.bytes')) {
                if (!($zip.Entries | Where-Object { $_.FullName -like "assets/HotUpdate/*$name" -and $_.Length -gt 0 })) { throw "APK missing $name" }
            }
        } finally { $zip.Dispose() }
        Assert-Source
        Get-FileHash APK/ProjectW-HybridCLR.apk
        Invoke-Git add -- APK/ProjectW-HybridCLR.apk Assets/HybridCLRGenerate/AOTGenericReferences.cs Assets/HybridCLRGenerate/link.xml Assets/AddressableAssetsData/AddressableAssetSettings.asset ProjectSettings/ProjectSettings.asset
        if (Invoke-Git diff --cached --name-only) { Invoke-Git commit -m 'Build development base APK' }
        Invoke-Git push origin ai-integration
        $source = Invoke-Git rev-parse HEAD
    }
    # Publish a matching patch after an APK build as well, so the existing channel cannot serve stale gameplay.
    $date = Get-Date -Format yyyyMMdd
    $tags = @(Invoke-Git ls-remote --tags origin "refs/tags/dev-$date-*")
    $sequence = 0
    foreach ($tag in $tags) { if ($tag -match "refs/tags/dev-$date-(\d{3})$") { $sequence = [Math]::Max($sequence, [int]$Matches[1]) } }
    if ($sequence -ge 999) { throw 'Daily patch version limit reached.' }
    $version = '{0}-{1:000}' -f $date, ($sequence + 1)
    $env:PROJECTW_PATCH_VERSION = $version
    Invoke-Unity @('-executeMethod','ProjectW.MilestonePrototype.Editor.HybridClrPocBuilder.BuildPatchFromCommandLine','-quit') (Join-Path $root "Logs/Deploy-Patch-$stamp.log")
    Assert-Source
    $directory = Join-Path $root "PatchBuild/dev-$version"
    $manifest = Get-Content -Raw (Join-Path $directory 'patch-manifest.json') | ConvertFrom-Json
    foreach ($file in $manifest.files) {
        $local = Get-Item -LiteralPath (Join-Path $directory $file.name)
        if ($local.Length -ne $file.size -or (Get-FileHash -LiteralPath $local.FullName).Hash -ne $file.sha256) { throw "Local patch integrity failure: $($file.name)" }
    }
    & (Join-Path $root 'tools/Publish-DevPatch.local.ps1') -Version $version -SkipBuild
    $pointer = Get-Content -Raw PatchChannels/dev.json | ConvertFrom-Json
    $public = Invoke-RestMethod -Uri $pointer.manifestUrl
    if ($public.patchVersion -ne $version) { throw 'Public patch manifest version mismatch.' }
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/BaekNothing/ProjectW/releases/tags/dev-$version"
    foreach ($file in $manifest.files) {
        $entry = @($public.files | Where-Object name -eq $file.name)
        if ($entry.Count -ne 1 -or $entry[0].size -ne $file.size -or $entry[0].sha256 -ne $file.sha256) { throw "Public manifest mismatch: $($file.name)" }
        $asset = @($release.assets | Where-Object name -eq $file.name)
        if ($asset.Count -ne 1 -or $asset[0].size -ne $file.size) { throw "Public release asset size mismatch: $($file.name)" }
        if ($Verification -eq 'Full') {
            $download = Join-Path $root "Logs/Verify-$stamp.bin"
            try {
                Invoke-WebRequest -UseBasicParsing -Uri $file.url -OutFile $download
                if ((Get-Item $download).Length -ne $file.size -or (Get-FileHash $download).Hash -ne $file.sha256) { throw "Public download integrity failure: $($file.name)" }
            } finally { if (Test-Path $download) { Remove-Item -LiteralPath $download } }
        }
    }
    Assert-Source
    Invoke-Git add -- PatchChannels/dev.json Assets/AddressableAssetsData/AddressableAssetSettings.asset ProjectSettings/ProjectSettings.asset
    Invoke-Git commit -m "Activate development patch dev-$version"
    Invoke-Git push origin ai-integration
    $publishedChannel = $null
    $channelDeadline = (Get-Date).AddMinutes(10)
    $publicChannelUrl = "https://raw.githubusercontent.com/BaekNothing/ProjectW/ai-integration/PatchChannels/dev.json?version=$version"
    do {
        try {
            $publishedChannel = Invoke-RestMethod -Headers @{'Cache-Control'='no-cache';'Pragma'='no-cache'} -Uri $publicChannelUrl
            if ($publishedChannel.manifestUrl -eq $pointer.manifestUrl) { break }
        } catch {
            $publishedChannel = $null
        }
        Start-Sleep -Seconds 5
    } while ((Get-Date) -lt $channelDeadline)
    if ($publishedChannel.manifestUrl -ne $pointer.manifestUrl) { throw 'Public channel has not updated yet.' }
    Write-Host "Deployment complete: dev-$version"
} finally { $lock.Dispose() }
