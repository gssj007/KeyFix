param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host "== KeyFix build ==" -ForegroundColor Cyan
$csproj = Join-Path $root "src\KeyFix.App\KeyFix.App.csproj"
$versionMatch = Select-String -Path $csproj -Pattern "<Version>([^<]+)</Version>" | Select-Object -First 1
$version = if ($versionMatch) { $versionMatch.Matches[0].Groups[1].Value } else { "1.0.0" }
Write-Host "Version: $version"

$artifacts = Join-Path $root "artifacts"
$publish = Join-Path $artifacts "publish"
if (Test-Path $artifacts) {
    Remove-Item $artifacts -Recurse -Force
}
New-Item -ItemType Directory -Force $publish | Out-Null

Write-Host "== Restore ==" -ForegroundColor Cyan
dotnet restore (Join-Path $root "KeyFix.sln")
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed." }

Write-Host "== Build ==" -ForegroundColor Cyan
dotnet build (Join-Path $root "KeyFix.sln") -c $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }

if (-not $SkipTests) {
    Write-Host "== Tests ==" -ForegroundColor Cyan
    dotnet test (Join-Path $root "tests\KeyFix.Tests\KeyFix.Tests.csproj") -c $Configuration --no-build --nologo
    if ($LASTEXITCODE -ne 0) { throw "Tests failed." }
}

Write-Host "== Publish self-contained single-file ==" -ForegroundColor Cyan
dotnet publish $csproj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false `
    -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# The PDB of the Core project is not needed in the user-facing artifact.
Get-ChildItem $publish -Filter "*.pdb" -ErrorAction SilentlyContinue | Remove-Item -Force

# Documentation for portable users and the installer.
Copy-Item (Join-Path $root "README.fa.md") $publish -Force
Copy-Item (Join-Path $root "README.md") $publish -Force
Copy-Item (Join-Path $root "LICENSE") $publish -Force
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.md") $publish -Force
Copy-Item (Join-Path $root "docs") $publish -Recurse -Force
Copy-Item (Join-Path $root "licenses") $publish -Recurse -Force
New-Item -ItemType Directory -Force (Join-Path $publish "assets") | Out-Null
Copy-Item (Join-Path $root "assets\logo-512.png") (Join-Path $publish "assets") -Force

Write-Host "== Portable ZIP ==" -ForegroundColor Cyan
$zip = Join-Path $artifacts "KeyFix-$version-portable.zip"
Compress-Archive -Path (Join-Path $publish "*") -DestinationPath $zip -CompressionLevel Optimal
Write-Host "Created $zip"

if (-not $SkipInstaller) {
    Write-Host "== Installer ==" -ForegroundColor Cyan
    $isccCandidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    ) | Where-Object { $_ -and (Test-Path $_) }

    $iscc = $isccCandidates | Select-Object -First 1
    if (-not $iscc) {
        Write-Warning "Inno Setup 6 (ISCC.exe) not found; setup was not built."
        Write-Warning "Install it with: winget install JRSoftware.InnoSetup"
    }
    else {
        Write-Host "Using $iscc"
        & $iscc "/DMyAppVersion=$version" (Join-Path $root "installer\KeyFix.iss")
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup compile failed." }
    }
}

Write-Host "== Checksums ==" -ForegroundColor Cyan
$hashTargets = @()
$publishExe = Get-Item (Join-Path $publish "KeyFix.exe")
$hashTargets += $publishExe
$hashTargets += Get-ChildItem $artifacts -File | Where-Object { $_.Extension -in @(".exe", ".zip") }
$sums = foreach ($f in $hashTargets) {
    $hash = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $name = if ($f.DirectoryName -eq $publish) { "publish\$($f.Name)" } else { $f.Name }
    "$hash  $name"
}
$sums | Set-Content (Join-Path $artifacts "SHA256SUMS.txt") -Encoding ASCII

Write-Host ""
Write-Host "== Done ==" -ForegroundColor Green
Get-ChildItem $artifacts -File | Select-Object Name, @{Name = "SizeMB"; Expression = { [math]::Round($_.Length / 1MB, 2) } } | Format-Table -AutoSize
Write-Host "Publish folder: $publish"
Write-Host "Checksums: $(Join-Path $artifacts 'SHA256SUMS.txt')"
