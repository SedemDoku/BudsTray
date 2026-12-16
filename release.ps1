# Builds the GitHub release downloads into out/release:
#   BudsTray-v<ver>-win-x64.zip        self-contained, runs on any Windows 10/11 x64 PC (main download)
#   BudsTray-v<ver>-win-x64-small.zip  needs the .NET 10 Desktop Runtime
#   BudsTray-Cli-v<ver>-win-x64.zip    probe / capture decoder, needs the .NET 10 Runtime
# Each zip holds the exe, LICENSE and README.txt. Prints sizes and SHA-256 for the release notes.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = (dotnet msbuild src/BudsTray -getProperty:Version -nologo).Trim()
if (-not $version) { throw 'Could not read <Version> from Directory.Build.props' }

dotnet test tests/BudsTray.Tests --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Tests failed: no release built' }

$root = 'out/release'
if (Test-Path $root) { Remove-Item -Recurse -Force $root }
$stage = Join-Path $root 'stage'

$builds = @(
    @{ Zip = "BudsTray-v$version-win-x64.zip";       Project = 'src/BudsTray';     SelfContained = $true }
    @{ Zip = "BudsTray-v$version-win-x64-small.zip"; Project = 'src/BudsTray';     SelfContained = $false }
    @{ Zip = "BudsTray-Cli-v$version-win-x64.zip";   Project = 'src/BudsTray.Cli'; SelfContained = $false }
)

$readme = (Get-Content packaging/README.txt -Raw).Replace('{VERSION}', "v$version")

foreach ($b in $builds) {
    $dir = Join-Path $stage ([IO.Path]::GetFileNameWithoutExtension($b.Zip))
    # @( ) keeps this a list even with one item, so the splat below passes it as one argument.
    $extra = @(if ($b.SelfContained) {
        # WPF's native parts go inside the exe too. No in-exe compression: it doubles memory use
        # (159 MB vs 79 MB private) and the zip is the same size without it (about 66 MB).
        '-p:IncludeNativeLibrariesForSelfExtract=true'
    })
    dotnet publish $b.Project -c Release -r win-x64 --self-contained $b.SelfContained `
        -p:PublishSingleFile=true -p:DebugType=none -p:GenerateDocumentationFile=false @extra -o $dir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "publish failed: $($b.Zip)" }
    Copy-Item LICENSE $dir
    Set-Content (Join-Path $dir 'README.txt') $readme -Encoding utf8
    Compress-Archive -Path (Join-Path $dir '*') -DestinationPath (Join-Path $root $b.Zip)
}

Remove-Item -Recurse -Force $stage
Get-ChildItem $root -Filter *.zip | ForEach-Object {
    '{0,-40} {1,8:N1} MB  sha256 {2}' -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower()
}
