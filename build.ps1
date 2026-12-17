$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options = @('/nologo','/optimize+','/platform:x64','/reference:System.Web.Extensions.dll','/warnaserror+','/resource:src\Controls.jsx,Controls.jsx')
    $sources = (Get-ChildItem -Path .\src\*.cs).FullName
    $test = Join-Path ([IO.Path]::GetTempPath()) ('PSPen.Tests.' + [guid]::NewGuid().ToString('N') + '.exe')
    try {
        & $compiler @options /target:exe /main:PSPen.Tests "/out:$test" @sources .\Tests.cs
        if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
        & $test
        if ($LASTEXITCODE -ne 0) { throw "Test failure" }
    } finally {
        if (Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
    }
    & $compiler @options /target:winexe /main:PSPen.Program /out:PSPen.exe @sources
    if ($LASTEXITCODE -ne 0) { throw "GUI build failed" }
    & $compiler @options /target:exe /main:PSPen.Cli /out:PSPen.Cli.exe @sources
    if ($LASTEXITCODE -ne 0) { throw "CLI build failed" }
} finally { Pop-Location }
