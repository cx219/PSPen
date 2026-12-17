$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
$exe=Join-Path ([IO.Path]::GetTempPath()) ("PSPen-Verify-"+[Guid]::NewGuid().ToString("N")+".exe")
try {
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /target:exe /platform:x64 /optimize+ "/out:$exe" /reference:System.Web.Extensions.dll Verify.cs ..\src\Motion.cs
    if ($LASTEXITCODE -ne 0) {throw 'Verifier build failed'}
    & $exe before native after pressure
    if ($LASTEXITCODE -ne 0) {throw 'Smoke test did not match expected result'}
} finally {
    if (Test-Path -LiteralPath $exe) {Remove-Item -LiteralPath $exe}
    Pop-Location
}
