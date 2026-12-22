param(
	[string]$Version = "",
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

$targets = @(
	@{
		Arch = "x64"
		Rid = "win-x64"
		ArchTag = "Win64"
		SelfContainedBool = "true"
		SelfContainedFlag = "1"
		ModeSuffix = ""
		EditionLabel = "Full"
		RuntimeLabel = "Self-Contained (.NET 10 included)"
		InstallerDesc = "Recommended for most PCs; works offline with zero dependencies"
		PortableDesc = "Unzip and run anywhere (USB / portable folder, zero dependencies)"
	},
	@{
		Arch = "x64"
		Rid = "win-x64"
		ArchTag = "Win64"
		SelfContainedBool = "false"
		SelfContainedFlag = "0"
		ModeSuffix = "_FxDep"
		EditionLabel = "FxDep"
		RuntimeLabel = "Framework-Dependent (.NET 10)"
		InstallerDesc = "Smaller download; automatically downloads .NET 10 Desktop Runtime if missing"
		PortableDesc = "Lightweight portable zip for PCs with .NET 10 Desktop Runtime installed"
	},
	@{
		Arch = "arm64"
		Rid = "win-arm64"
		ArchTag = "ARM64"
		SelfContainedBool = "true"
		SelfContainedFlag = "1"
		ModeSuffix = ""
		EditionLabel = "Full"
		RuntimeLabel = "Self-Contained (.NET 10 included)"
		InstallerDesc = "Native ARM64 installer with bundled runtime; works offline"
		PortableDesc = "Native ARM64 portable zip with bundled runtime"
	},
	@{
		Arch = "arm64"
		Rid = "win-arm64"
		ArchTag = "ARM64"
		SelfContainedBool = "false"
		SelfContainedFlag = "0"
		ModeSuffix = "_FxDep"
		EditionLabel = "FxDep"
		RuntimeLabel = "Framework-Dependent (.NET 10)"
		InstallerDesc = "Lightweight ARM64 installer; auto-downloads .NET 10 Desktop Runtime if missing"
		PortableDesc = "Lightweight ARM64 portable zip (requires .NET 10 Desktop Runtime)"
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
		@{ Name = $installerName; Path = $finalInstaller; Format = "Installer (.exe)"; Desc = $t.InstallerDesc },
		@{ Name = $portableName; Path = $finalPortable; Format = "Portable (.zip)"; Desc = $t.PortableDesc }
	)) {
		$item = Get-Item $pkg.Path
		if ($item.Length -le 0) {
			throw "Generated artifact is empty: $($pkg.Path)"
		}
		$hash = (Get-FileHash -Path $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
		$sizeMb = ("{0:N1} MB" -f ($item.Length / 1MB))
		$builtRecords.Add([PSCustomObject]@{
			ArchTag = $t.ArchTag
			Format = $pkg.Format
			Edition = $t.EditionLabel
			Runtime = $t.RuntimeLabel
			FileName = $pkg.Name
			Size = $sizeMb
			Sha256 = $hash
			Description = $pkg.Desc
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

# Generate structured Release Notes Markdown tables
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('## Download Guide')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('- **Installer (`.exe`)**: Installs to `Program Files`, creates a Start Menu shortcut, and stores user data in `%LocalAppData%\RainbowWolfer\YiffBrowser`.')
[void]$sb.AppendLine('- **Portable (`.zip`)**: No installation required. Ships with `.portable` enabled so settings, tabs, collections, and default cache stay self-contained inside `UserData\` next to `YiffBrowser.exe` (can also be toggled in **Settings -> Storage**).')
[void]$sb.AppendLine('- **Full vs `FxDep`**: **Full** bundles the .NET 10 runtime for offline use; **`FxDep`** (Framework-Dependent) is a much smaller download that uses your system''s .NET 10 Desktop Runtime (the `FxDep` Installer downloads and installs .NET 10 automatically if needed).')
[void]$sb.AppendLine('')

foreach ($group in @(
	@{ Tag = "Win64"; Heading = "### Windows x64 (64-bit Intel / AMD — Standard PCs)" },
	@{ Tag = "ARM64"; Heading = "### Windows ARM64 (Qualcomm Snapdragon / Windows on ARM)" }
)) {
	[void]$sb.AppendLine($group.Heading)
	[void]$sb.AppendLine("")
	[void]$sb.AppendLine("| Package | Type | Runtime | Size | Notes |")
	[void]$sb.AppendLine("| :--- | :--- | :--- | ---: | :--- |")
	foreach ($row in ($builtRecords | Where-Object { $_.ArchTag -eq $group.Tag })) {
		[void]$sb.AppendLine("| ``$($row.FileName)`` | **$($row.Format)** | $($row.Runtime) | $($row.Size) | $($row.Description) |")
	}
	[void]$sb.AppendLine("")
}

[void]$sb.AppendLine("<details>")
[void]$sb.AppendLine("<summary><strong>SHA-256 Checksums</strong> (also available in <code>SHA256SUMS.txt</code>)</summary>")
[void]$sb.AppendLine("")
[void]$sb.AppendLine('```text')
foreach ($line in $checksumLines) {
	[void]$sb.AppendLine($line)
}
[void]$sb.AppendLine('```')
[void]$sb.AppendLine("</details>")
[void]$sb.AppendLine("")

[System.IO.File]::WriteAllText($resolvedNotesPath, $sb.ToString(), $utf8NoBom)

Write-Host ""
Write-Host "============================================================"
Write-Host "[SUCCESS] Built all 8 release artifacts + SHA256SUMS.txt"
Write-Host "          Artifacts: $resolvedOutDir"
Write-Host "          Notes:     $resolvedNotesPath"
Write-Host "============================================================"
Get-ChildItem $resolvedOutDir | Format-Table Name, Length -AutoSize
