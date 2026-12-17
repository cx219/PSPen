# Live test in disposable documents. Run with Photoshop idle, using a round brush.
param([string]$Pen=(Join-Path $PSScriptRoot '..\PSPen.Cli.exe'))
$ErrorActionPreference='Stop'
$pen=(Resolve-Path -LiteralPath $Pen).Path
$work=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('PSPen '+[guid]::NewGuid().ToString('N')))
$owned=[System.Collections.Generic.List[int]]::new()
$script:n=0
function Assert-PSPen([bool]$condition,[string]$message){
    if(!$condition){ throw "Check failed $message" }
    $script:n++
}
function Invoke-PSPen {
    $v=& $pen @args
    if($LASTEXITCODE -ne 0){throw "Command failed $args"}
    $v | ConvertFrom-Json
}
function Expect-Rejection {
    $null=& $pen @args 2>&1
    Assert-PSPen ($LASTEXITCODE -ne 0) "expected rejection $args"
}
function Close-Scratch([int]$doc){
    if(!$owned.Contains($doc)){throw "Not owned"}
    $null=Invoke-PSPen activate $doc
    $null=Invoke-PSPen close $doc discard
    [void]$owned.Remove($doc)
}
function Pixel([int]$doc,[int]$x,[int]$y){(Invoke-PSPen sample $doc $x $y).color}
$initial=Invoke-PSPen list
$old=Invoke-PSPen brush
$plan=Join-Path $PSScriptRoot 'line.json'
"Artifacts $($work.FullName)"
try {
    Assert-PSPen ($old.tool -eq 'paintbrushTool' -and $old.hardness -ne $null) 'choose round brush for this test'
    $null=Invoke-PSPen tool brush
    $b=Invoke-PSPen brush 12 100 15
    Assert-PSPen ($b.diameter -eq 12 -and $b.hardness -eq 100 -and $b.spacing -eq 15) 'set brush'
    $null=Invoke-PSPen color '1D4082'
    Assert-PSPen ((Invoke-PSPen color).color -eq '1D4082') 'set color'
    Expect-Rejection color zz1122
    Expect-Rejection brush -1
    foreach($dpi in @(72,144,300)){
        $doc=Invoke-PSPen new 480 360 '回归 test 中文' white $dpi
        $d=$doc.document; $owned.Add($d)
        Assert-PSPen ($doc.dpi -eq $dpi -and $doc.width -eq 480 -and $doc.height -eq 360) "create $dpi"
        Expect-Rejection draw $plan $d 900000 brush
        Expect-Rejection layer $d $doc.layer delete confirm
        $paint=Invoke-PSPen draw $plan $d $doc.layer brush
        Assert-PSPen ($paint.singleUndo -and $paint.completed -eq 2) 'single undo'
        Assert-PSPen ((Pixel $d 80 40) -eq '1D4082' -and (Pixel $d 290 240) -eq '1D4082') "line and dot $dpi"
        Assert-PSPen ((Pixel $d 320 295) -eq 'FFFFFF') 'blank'
        $null=Invoke-PSPen undo $d
        Assert-PSPen ((Pixel $d 80 40) -eq 'FFFFFF') 'undo'
        $null=Invoke-PSPen redo $d
        Assert-PSPen ((Pixel $d 80 40) -eq '1D4082') 'redo'
        if($dpi -ne 300){Close-Scratch $d}
    }
    $l=$paint.layer
    $dup=Invoke-PSPen duplicate $d '工作副本'
    $owned.Add($dup.document)
    Assert-PSPen ($dup.document -ne $d) 'duplicate'
    Expect-Rejection layers $d
    Expect-Rejection layer $d $l hide
    $null=Invoke-PSPen activate $d
    Close-Scratch $dup.document
    $null=Invoke-PSPen activate $d
    Expect-Rejection close $d
    $title='笔触 "蓝色" <测试> \'
    $result=Invoke-PSPen layer $d $l rename $title
    Assert-PSPen ($result.name -ceq $title) 'Unicode layer name'
    Assert-PSPen (!(Invoke-PSPen layer $d $l hide).visible) 'hide'
    Assert-PSPen ((Pixel $d 80 40) -eq 'FFFFFF') 'hidden pixel'
    $null=Invoke-PSPen layer $d $l show
    $copy=(Invoke-PSPen layer $d $l duplicate '副本').layer
    Assert-PSPen ($copy -ne $l) 'duplicate layer'
    $result=Invoke-PSPen layer $d $copy opacity 50
    Assert-PSPen ([Math]::Abs($result.opacity-50) -lt 1) 'opacity'
    Assert-PSPen ((Invoke-PSPen layer $d $copy blend multiply).blend -like '*MULTIPLY') 'blend'
    $oldBox=$result.bounds
    $result=Invoke-PSPen layer $d $copy translate 13 -8
    Assert-PSPen ($result.bounds[0]-$oldBox[0] -eq 13 -and $result.bounds[1]-$oldBox[1] -eq -8) 'translate'
    $null=Invoke-PSPen layer $d $copy move-after $l
    Assert-PSPen ((Invoke-PSPen layers $d).layers[0].layer -eq $l) 'move-after'
    $null=Invoke-PSPen layer $d $copy move-before $l
    Assert-PSPen ((Invoke-PSPen layers $d).layers[0].layer -eq $copy) 'move-before'
    $group=(Invoke-PSPen group-new $d '层组').layer
    $result=Invoke-PSPen layer $d $copy into $group
    Assert-PSPen ($result.parent -eq $group) 'group parent'
    Assert-PSPen ((Invoke-PSPen layers $d).layers.Count -eq 4) 'recursive list'
    Expect-Rejection layer $d $group delete
    $null=Invoke-PSPen layer $d $group delete confirm
    $null=Invoke-PSPen layer $d $l select
    $a=(Invoke-PSPen layer-new $d '底色').layer
    $null=Invoke-PSPen fill $d $a 'D27E32'
    Assert-PSPen ((Pixel $d 100 100) -eq 'D27E32') 'fill'
    $b=(Invoke-PSPen layer $d $a duplicate '叠色').layer
    $merged=(Invoke-PSPen layer $d $b merge-down $a).layer
    Assert-PSPen ((Invoke-PSPen layers $d).layers.Count -eq 3) 'merge'
    $null=Invoke-PSPen layer $d $merged hide
    foreach($op in @('filter blur 5','filter sharpen','filter median 2','adjust brightness 20 15','adjust hsl 95 20 -10','adjust levels 20 200 0.8','adjust invert','adjust desaturate')){
        $tokens=$op.Split(' ')
        $params=@($tokens[0],$d,$l)+$tokens[1..($tokens.Length-1)]
        $effect=Invoke-PSPen @params
        Assert-PSPen ($effect.layer -ne $l -and $effect.source -eq $l) "$op copy"
        $pixel=Pixel $d 120 40
        if($op -like 'adjust*' -or $op -eq 'filter blur 5'){Assert-PSPen ($pixel -ne '1D4082') "$op pixel $pixel"}
        $null=Invoke-PSPen undo $d
        Assert-PSPen ((Pixel $d 120 40) -eq '1D4082') "$op undo"
    }
    $null=Invoke-PSPen layer $d $l select
    $h=Invoke-PSPen history $d
    $thumb=Invoke-PSPen preview $d (Join-Path $work.FullName '预览图.png') 240
    Assert-PSPen ($thumb.width -eq 240 -and $thumb.height -eq 180) 'thumbnail'
    $jpg=Invoke-PSPen export $d (Join-Path $work.FullName '成品.jpg') 10
    $png=Invoke-PSPen export $d (Join-Path $work.FullName '成品.png')
    Assert-PSPen ($jpg.bytes -gt 100 -and $png.bytes -gt 100) 'export'
    Expect-Rejection export $d $png.path
    Expect-Rejection save $d $png.path
    Expect-Rejection sample $d 480 360
    Assert-PSPen ((Invoke-PSPen history $d).historyID -eq $h.historyID) 'history unchanged'
    $saved=Invoke-PSPen save $d (Join-Path $work.FullName '分层 300.psd')
    Assert-PSPen ($saved.saved -and $saved.bytes -gt 100) 'PSD'
    Expect-Rejection save $d $saved.path
    $null=Invoke-PSPen close $d
    [void]$owned.Remove($d)
    $reopen=Invoke-PSPen open $saved.path
    $d=$reopen.document;$owned.Add($d)
    Assert-PSPen ($reopen.dpi -eq 300 -and $reopen.layerCount -eq 3 -and (Pixel $d 80 40) -eq '1D4082') 'PSD round-trip'
    Close-Scratch $d
    $transparent=Invoke-PSPen new 480 360 '透明底' transparent
    $d=$transparent.document;$owned.Add($d)
    $t=Invoke-PSPen draw $plan $d $transparent.layer taper
    Assert-PSPen ($t.completed -eq 2) 'taper'
    Assert-PSPen ((Invoke-PSPen sample $d 200 250).alpha -eq 0) 'transparent sample'
    Assert-PSPen ((Invoke-PSPen sample $d 120 40).alpha -eq 255) 'opaque sample'
    $after=Invoke-PSPen brush
    Assert-PSPen ($after.diameter -eq 12 -and $after.hardness -eq 100 -and $after.spacing -eq 15 -and $old.smoothing -eq $after.smoothing) 'brush preserved'
    $null=Invoke-PSPen export $d (Join-Path $work.FullName '透明.png')
    Close-Scratch $d
} finally {
    foreach($ownedId in @($owned)){Close-Scratch $ownedId}
    if($initial.active){$null=Invoke-PSPen activate $initial.active}
    if($old.tool -eq 'paintbrushTool' -and $old.hardness -ne $null){
        $null=Invoke-PSPen brush $old.diameter $old.hardness $old.spacing
        $null=Invoke-PSPen color $old.color
    }
}
$final=Invoke-PSPen list
Assert-PSPen ($initial.active -eq $final.active -and $initial.documents.Count -eq $final.documents.Count) 'restore windows'
"PASS $script:n live assertions"
