param(
	[string]$Version = "",
	[string]$Tag = "",
	[string]$Repository = "",
	[string]$OutputDir = "release-artifacts",
	[string]$NotesPath = "bin\Publish\RELEASE_NOTES.md"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-PeMachineHex([string]$FilePath) {
	$stream = [System.IO.File]::OpenRead($FilePath)
	try {
		$reader = New-Object System.IO.BinaryReader($stream)
		[void]$stream.Seek(0x3C, [System.IO.SeekOrigin]::Begin)
		$peOffset = $reader.ReadInt32()
		[void]$stream.Seek($peOffset + 4, [System.IO.SeekOrigin]::Begin)
		return ("0x{0:X4}" -f $reader.ReadUInt16())
	} finally {
		$stream.Dispose()
	}
}

function Assert-NativeArchitecture([string]$PublishDir, [string]$ExpectedMachine) {
	$exePath = Join-Path $PublishDir "YiffBrowser.exe"
	$exeMachine = Get-PeMachineHex $exePath
	if ($exeMachine -ne $ExpectedMachine) {
		throw "Architecture mismatch for ${exePath}: expected $ExpectedMachine, actual $exeMachine"
	}

	$ffmpegDir = Join-Path $PublishDir "FFmpeg"
	$ffmpegDlls = Get-ChildItem -Path $ffmpegDir -Filter "*.dll" -File
	if ($ffmpegDlls.Count -lt 7) {
		throw "Expected 7 FFmpeg DLLs in $ffmpegDir, found $($ffmpegDlls.Count)."
	}
	foreach ($dll in $ffmpegDlls) {
		$dllMachine = Get-PeMachineHex $dll.FullName
		if ($dllMachine -ne $ExpectedMachine) {
			throw "FFmpeg DLL architecture mismatch for $($dll.FullName): expected $ExpectedMachine, actual $dllMachine"
		}
	}
}

function Resolve-RepositorySlug([string]$ExplicitRepo) {
	if (-not [string]::IsNullOrWhiteSpace($ExplicitRepo)) {
		return $ExplicitRepo.Trim().Trim('/')
	}
	if (-not [string]::IsNullOrWhiteSpace($env:GITHUB_REPOSITORY)) {
		return $env:GITHUB_REPOSITORY.Trim().Trim('/')
	}
	try {
		$remoteUrl = (& git remote get-url origin 2>$null)
		if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($remoteUrl)) {
			if ($remoteUrl.Trim() -match 'github\.com[:/]([^/]+/[^/.]+?)(\.git)?$') {
				return $Matches[1]
			}
		}
	} catch {
	}
	return "RainbowWolfer/YiffBrowser"
}

function Extract-ChangelogSection([string]$ChangelogFile, [string]$TargetVersion) {
	if (-not (Test-Path $ChangelogFile)) {
		return ""
	}

	$lines = Get-Content -Path $ChangelogFile -Encoding UTF8
	foreach ($sectionHeader in @($TargetVersion, "Unreleased")) {
		$escaped = [regex]::Escape($sectionHeader)
		$headerPattern = "^\s*##\s+\[$escaped\]"
		$capturing = $false
		$captured = New-Object System.Collections.Generic.List[string]

		foreach ($line in $lines) {
			if (-not $capturing) {
				if ($line -match $headerPattern) {
					$capturing = $true
				}
				continue
			}

			if ($line -match '^\s*##\s+\[') {
				break
			}
			$captured.Add($line)
		}

		if ($capturing) {
			$body = ($captured -join "`r`n").Trim()
			if (-not [string]::IsNullOrWhiteSpace($body)) {
				return $body
			}
		}
	}

	return ""
}

function Get-GitChangesSection([string]$CurrentTag, [string]$RepoSlug) {
	$previousTag = ""
	try {
		$mergedTags = @(& git tag --merged HEAD --sort=-v:refname 2>$null)
		if ($LASTEXITCODE -eq 0 -and $mergedTags.Count -gt 0) {
			foreach ($candidate in $mergedTags) {
				$clean = "$candidate".Trim()
				if ([string]::IsNullOrWhiteSpace($clean)) {
					continue
				}
				if ($clean -ieq $CurrentTag) {
					continue
				}
				if ($clean -match '^v\d+') {
					$previousTag = $clean
					break
				}
			}
		}
	} catch {
	}

	$rangeSpec = if (-not [string]::IsNullOrWhiteSpace($previousTag)) {
		"$previousTag..HEAD"
	} else {
		"HEAD"
	}

	$commitLines = New-Object System.Collections.Generic.List[string]
	try {
		$logArgs = @("log", $rangeSpec, "--no-merges", "--pretty=format:%H|%h|%s")
		if ([string]::IsNullOrWhiteSpace($previousTag)) {
			$logArgs = @("log", "-n", "30", "--no-merges", "--pretty=format:%H|%h|%s")
		}
		$rawCommits = @(& git @logArgs 2>$null)
		if ($LASTEXITCODE -eq 0) {
			foreach ($entry in $rawCommits) {
				$text = "$entry".Trim()
				if ([string]::IsNullOrWhiteSpace($text)) {
					continue
				}
				$parts = $text -split '\|', 3
				if ($parts.Count -lt 3) {
					continue
				}
				$fullSha = $parts[0].Trim()
				$shortSha = $parts[1].Trim()
				$subject = $parts[2].Trim()
				$commitUrl = "https://github.com/$RepoSlug/commit/$fullSha"
				$commitLines.Add("- $subject ( [``$shortSha``]($commitUrl) )")
			}
		}
	} catch {
	}

	return [PSCustomObject]@{
		PreviousTag = $previousTag
		CommitLines = $commitLines
	}
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $repoRoot

if ([string]::IsNullOrWhiteSpace($Version)) {
	[xml]$props = Get-Content (Join-Path $repoRoot "Directory.Build.props")
	$Version = ($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1).Trim()
}
$Version = $Version.TrimStart('v', 'V')
if ([string]::IsNullOrWhiteSpace($Version)) {
	throw "Could not resolve application version."
}

if ([string]::IsNullOrWhiteSpace($Tag)) {
	if ($env:GITHUB_REF_TYPE -eq 'tag' -and -not [string]::IsNullOrWhiteSpace($env:GITHUB_REF_NAME)) {
		$Tag = $env:GITHUB_REF_NAME.Trim()
	} else {
		$Tag = "v$Version"
	}
}

$repoSlug = Resolve-RepositorySlug -ExplicitRepo $Repository
$downloadBaseUrl = "https://github.com/$repoSlug/releases/download/$Tag"

$resolvedOutDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $repoRoot $OutputDir }
$resolvedNotesPath = if ([System.IO.Path]::IsPathRooted($NotesPath)) { $NotesPath } else { Join-Path $repoRoot $NotesPath }

if (Test-Path $resolvedOutDir) {
	Remove-Item $resolvedOutDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $resolvedOutDir | Out-Null

$notesParent = Split-Path -Parent $resolvedNotesPath
if (-not [string]::IsNullOrWhiteSpace($notesParent)) {
	New-Item -ItemType Directory -Force -Path $notesParent | Out-Null
}

$publishScript = Join-Path $repoRoot "Scripts\Publish Win64.bat"
$installerScript = Join-Path $repoRoot "Installer\Build Installer.bat"
$installerOutDir = Join-Path $repoRoot "Installer\Output"
$matrixRoot = Join-Path $repoRoot "bin\Publish\matrix"
$portableMarkerText = "Yiff Browser portable mode marker. Delete this file to store data in Windows LocalAppData.`r`n"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# Order: Framework-dependent FIRST (default, no suffix), Self-contained SECOND (_SelfContained)
$targets = @(
	@{
		Arch = "x64"
		Rid = "win-x64"
		ArchTag = "Win64"
		SelfContainedBool = "false"
		SelfContainedFlag = "0"
		ModeSuffix = ""
		RuntimeKey = "FxDep"
	},
	@{
		Arch = "x64"
		Rid = "win-x64"
		ArchTag = "Win64"
		SelfContainedBool = "true"
		SelfContainedFlag = "1"
		ModeSuffix = "_SelfContained"
		RuntimeKey = "SelfContained"
	},
	@{
		Arch = "arm64"
		Rid = "win-arm64"
		ArchTag = "ARM64"
		SelfContainedBool = "false"
		SelfContainedFlag = "0"
		ModeSuffix = ""
		RuntimeKey = "FxDep"
	},
	@{
		Arch = "arm64"
		Rid = "win-arm64"
		ArchTag = "ARM64"
		SelfContainedBool = "true"
		SelfContainedFlag = "1"
		ModeSuffix = "_SelfContained"
		RuntimeKey = "SelfContained"
	}
)

$builtRecords = New-Object System.Collections.Generic.List[object]

foreach ($t in $targets) {
	$slug = "$($t.Rid)-$(if ($t.SelfContainedFlag -eq '1') { 'sc' } else { 'fxdep' })"
	$pubDir = Join-Path $matrixRoot $slug

	Write-Host ""
	Write-Host "============================================================"
	Write-Host "[MATRIX] Publishing $slug (Version $Version)..."
	Write-Host "============================================================"

	& cmd.exe /c "call `"$publishScript`" --no-pause --rid $($t.Rid) --self-contained $($t.SelfContainedBool) --version `"$Version`" --output `"$pubDir`""
	if ($LASTEXITCODE -ne 0) {
		throw "Publish failed for $slug (exit code $LASTEXITCODE)."
	}

	$expectedMachine = if ($t.Arch -eq "arm64") { "0xAA64" } else { "0x8664" }
	Assert-NativeArchitecture -PublishDir $pubDir -ExpectedMachine $expectedMachine
	Write-Host "[VERIFY] Verified PE machine $expectedMachine for YiffBrowser.exe and all FFmpeg DLLs in $slug."

	Get-ChildItem -Path $pubDir -Filter "*.pdb" -Recurse -File -ErrorAction SilentlyContinue | Remove-Item -Force
	$markerFile = Join-Path $pubDir ".portable"
	if (Test-Path $markerFile) {
		Remove-Item $markerFile -Force
	}

	# 1. Build Inno Setup 7 Installer (without .portable marker)
	$installerName = "YiffBrowser_V$($Version)_$($t.ArchTag)$($t.ModeSuffix)_Installer.exe"
	& cmd.exe /c "call `"$installerScript`" --no-pause --arch $($t.Arch) --self-contained $($t.SelfContainedFlag) --version `"$Version`" --input-dir `"$pubDir`""
	if ($LASTEXITCODE -ne 0) {
		throw "Installer build failed for $installerName (exit code $LASTEXITCODE)."
	}

	$builtInstaller = Join-Path $installerOutDir $installerName
	if (-not (Test-Path $builtInstaller)) {
		throw "Expected installer output not found: $builtInstaller"
	}

	$finalInstaller = Join-Path $resolvedOutDir $installerName
	Copy-Item -Path $builtInstaller -Destination $finalInstaller -Force

	# 2. Stamp .portable marker and package Portable ZIP
	[System.IO.File]::WriteAllText($markerFile, $portableMarkerText, $utf8NoBom)
	$portableName = "YiffBrowser_V$($Version)_$($t.ArchTag)$($t.ModeSuffix)_Portable.zip"
	$finalPortable = Join-Path $resolvedOutDir $portableName
	if (Test-Path $finalPortable) {
		Remove-Item $finalPortable -Force
	}
	[System.IO.Compression.ZipFile]::CreateFromDirectory($pubDir, $finalPortable, [System.IO.Compression.CompressionLevel]::Optimal, $false)

	foreach ($pkg in @(
		@{ Name = $installerName; Path = $finalInstaller; FormatKey = "Installer" },
		@{ Name = $portableName; Path = $finalPortable; FormatKey = "Portable" }
	)) {
		$item = Get-Item $pkg.Path
		if ($item.Length -le 0) {
			throw "Generated artifact is empty: $($pkg.Path)"
		}
		$hash = (Get-FileHash -Path $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
		$sizeMb = ("{0:N1} MB" -f ($item.Length / 1MB))
		$builtRecords.Add([PSCustomObject]@{
			ArchTag = $t.ArchTag
			FormatKey = $pkg.FormatKey
			RuntimeKey = $t.RuntimeKey
			FileName = $pkg.Name
			DownloadUrl = "$downloadBaseUrl/$($pkg.Name)"
			Size = $sizeMb
			Sha256 = $hash
		})
	}
}

if ($builtRecords.Count -ne 8) {
	throw "Expected 8 matrix artifacts, but built $($builtRecords.Count)."
}

# Write SHA256SUMS.txt
$checksumLines = $builtRecords | ForEach-Object { "$($_.Sha256)  $($_.FileName)" }
$checksumPath = Join-Path $resolvedOutDir "SHA256SUMS.txt"
[System.IO.File]::WriteAllLines($checksumPath, $checksumLines, $utf8NoBom)

function Get-MatrixCellLink([string]$ArchTag, [string]$FormatKey, [string]$RuntimeKey) {
	$rec = $builtRecords | Where-Object {
		$_.ArchTag -eq $ArchTag -and $_.FormatKey -eq $FormatKey -and $_.RuntimeKey -eq $RuntimeKey
	} | Select-Object -First 1
	if ($null -eq $rec) {
		throw "Missing matrix record for $ArchTag / $FormatKey / $RuntimeKey"
	}
	return "[Download ($($rec.Size))]($($rec.DownloadUrl))"
}

# Generate 4-section Release Notes: Download -> Overview -> Changes -> SHA256
$sb = New-Object System.Text.StringBuilder

# 1. Download
[void]$sb.AppendLine('## Download')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('> Framework-dependent builds require the **.NET 10 Desktop Runtime** for the matching architecture (the **Full (Installer)** downloads and installs it automatically if missing); self-contained builds include the runtime.')
[void]$sb.AppendLine('> Portable builds store settings, tabs, collections, and default cache inside a local `UserData` folder next to `YiffBrowser.exe` (configurable in **Settings -> Storage**).')
[void]$sb.AppendLine('')

foreach ($group in @(
	@{ Tag = "Win64"; Heading = "### 64-bit Windows (x64)" },
	@{ Tag = "ARM64"; Heading = "### ARM64 Windows" }
)) {
	$fxInst = Get-MatrixCellLink -ArchTag $group.Tag -FormatKey "Installer" -RuntimeKey "FxDep"
	$scInst = Get-MatrixCellLink -ArchTag $group.Tag -FormatKey "Installer" -RuntimeKey "SelfContained"
	$fxPort = Get-MatrixCellLink -ArchTag $group.Tag -FormatKey "Portable" -RuntimeKey "FxDep"
	$scPort = Get-MatrixCellLink -ArchTag $group.Tag -FormatKey "Portable" -RuntimeKey "SelfContained"

	[void]$sb.AppendLine($group.Heading)
	[void]$sb.AppendLine('')
	[void]$sb.AppendLine('| Edition | Framework-dependent | Self-contained |')
	[void]$sb.AppendLine('| :--- | :--- | :--- |')
	[void]$sb.AppendLine("| **Full (Installer)** | $fxInst | $scInst |")
	[void]$sb.AppendLine("| **Portable** | $fxPort | $scPort |")
	[void]$sb.AppendLine('')
}

# 2. Overview (from CHANGELOG.md [Version] or [Unreleased])
$overviewBody = Extract-ChangelogSection -ChangelogFile (Join-Path $repoRoot "CHANGELOG.md") -TargetVersion $Version
if (-not [string]::IsNullOrWhiteSpace($overviewBody)) {
	[void]$sb.AppendLine('## Overview')
	[void]$sb.AppendLine('')
	[void]$sb.AppendLine($overviewBody)
	[void]$sb.AppendLine('')
}

# 3. Changes (from Git history since previous tag)
$changesInfo = Get-GitChangesSection -CurrentTag $Tag -RepoSlug $repoSlug
if ($changesInfo.CommitLines.Count -gt 0 -or -not [string]::IsNullOrWhiteSpace($changesInfo.PreviousTag)) {
	[void]$sb.AppendLine('## Changes')
	[void]$sb.AppendLine('')
	if (-not [string]::IsNullOrWhiteSpace($changesInfo.PreviousTag)) {
		[void]$sb.AppendLine("Previous tag: ``$($changesInfo.PreviousTag)``")
		[void]$sb.AppendLine('')
	}
	foreach ($commitLine in $changesInfo.CommitLines) {
		[void]$sb.AppendLine($commitLine)
	}
	[void]$sb.AppendLine('')
}

# 4. SHA256 Table
[void]$sb.AppendLine('## SHA256')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('| File | SHA256 |')
[void]$sb.AppendLine('| :--- | :--- |')
foreach ($rec in $builtRecords) {
	[void]$sb.AppendLine("| ``$($rec.FileName)`` | ``$($rec.Sha256)`` |")
}
[void]$sb.AppendLine('')

[System.IO.File]::WriteAllText($resolvedNotesPath, $sb.ToString(), $utf8NoBom)

Write-Host ""
Write-Host "============================================================"
Write-Host "[SUCCESS] Built all 8 release artifacts + SHA256SUMS.txt"
Write-Host "          Artifacts: $resolvedOutDir"
Write-Host "          Notes:     $resolvedNotesPath"
Write-Host "============================================================"
Get-ChildItem $resolvedOutDir | Format-Table Name, Length -AutoSize
