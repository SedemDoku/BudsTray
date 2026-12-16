# Builds the tray app and the CLI as small framework-dependent single files (needs the .NET 10 Desktop Runtime).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$targets = @(
    @{ Project = 'src/BudsTray';     Out = 'out/app' },
    @{ Project = 'src/BudsTray.Cli'; Out = 'out/cli' }
)

foreach ($t in $targets) {
    if (Test-Path $t.Out) { Remove-Item -Recurse -Force $t.Out }
    dotnet publish $t.Project -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -p:GenerateDocumentationFile=false -o $t.Out --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "publish failed: $($t.Project)" }
}

foreach ($t in $targets) {
    $bytes = (Get-ChildItem $t.Out -Recurse -File | Measure-Object Length -Sum).Sum
    '{0,-8} {1,8:N0} KB  ({2})' -f $t.Out, ($bytes / 1KB), ((Get-ChildItem $t.Out -File).Name -join ', ')
}
