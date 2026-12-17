#requires -Version 7.0
# Build the Windows distribution and the self-contained Codex skill from source.
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    & .\build.ps1
    & .\qa\verify.ps1
    $out = (New-Item -ItemType Directory -Path .\dist -Force).FullName
    $skill = 'skill/photoshop-pen'
    $scripts = New-Item -ItemType Directory -Path "$skill/scripts" -Force
    Copy-Item -LiteralPath .\PSPen.Cli.exe -Destination $scripts.FullName -Force

    function Write-PSPenArchive([string]$name, [System.Collections.IDictionary]$entries) {
        $path = Join-Path $out $name
        $stream = [IO.File]::Create($path)
        try {
            $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
            try {
                foreach ($entry in $entries.GetEnumerator()) {
                    $file = (Resolve-Path -LiteralPath $entry.Value).Path
                    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, $entry.Key)
                }
            } finally { $zip.Dispose() }
        } finally { $stream.Dispose() }
    }

    $entries = [ordered]@{'photoshop-pen/LICENSE' = 'LICENSE'}
    foreach ($file in 'SKILL.md','agents/openai.yaml','references/commands.md','references/plan.md','scripts/PSPen.Cli.exe') {
        $entries["photoshop-pen/$file"] = "$skill/$file"
    }
    Write-PSPenArchive 'photoshop-pen.zip' $entries

    $entries = [ordered]@{}
    foreach ($file in 'PSPen.exe','PSPen.Cli.exe','LICENSE','README.md','使用说明.md','qa/line.json','qa/stress.json','qa/taper.json','qa/sun/sun.json','qa/sun/rays.json','qa/sun/smile.json','qa/sun/晴日笑脸.png','qa/测试记录.md','qa/before.png','qa/native.png','qa/after.png','qa/pressure.png') {
        $entries[$file] = $file
    }
    foreach ($file in 'SKILL.md','agents/openai.yaml','references/commands.md','references/plan.md','scripts/PSPen.Cli.exe') {
        $entries["$skill/$file"] = "$skill/$file"
    }
    Write-PSPenArchive 'PSPen-win-x64.zip' $entries
    $sums = foreach ($name in 'PSPen-win-x64.zip','photoshop-pen.zip') {
        $hash = Get-FileHash -LiteralPath (Join-Path $out $name) -Algorithm SHA256
        "$($hash.Hash.ToLowerInvariant())  $name"
    }
    $sums | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
    $sums
} finally { Pop-Location }
