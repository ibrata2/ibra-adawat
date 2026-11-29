# Runs every IBMC tool the command line offers on the sample files and writes a report.
# Usage: pwsh qa/windows.ps1 -Cli <ibmc-cli.exe> -Samples <folder> -Out <folder>
param([string]$Cli, [string]$Samples, [string]$Out, [int]$Timeout = 900)

$ErrorActionPreference = "Continue"
New-Item -ItemType Directory -Force $Out | Out-Null
$work = Join-Path $Out "work"
New-Item -ItemType Directory -Force $work | Out-Null

$groups = @(
  @("clip.mp4"), @("vertical.mov"), @("song.mp3"), @("song.m4a"), @("song.wav"), @("song.flac"), @("speech.wav"),
  @("photo.jpg"), @("person.png"), @("art.webp"), @("doc.pdf"), @("notes.md"), @("table.csv"), @("text.txt"), @("bundle.zip"),
  @("clip.mp4", "clip2.mp4"), @("doc.pdf", "doc2.pdf"), @("photo.jpg", "person.png"), @("photo.jpg", "person.png", "song.mp3"),
  @("clip.mp4", "clip.srt")
)

$rows = New-Object System.Collections.Generic.List[string]
$rows.Add("| Files | Tool | Result | Seconds | Output / message |")
$rows.Add("|---|---|---|---|---|")
$n = 0
$failed = 0
foreach ($group in $groups) {
  $label = $group -join " + "
  $paths = @($group | ForEach-Object { Join-Path $Samples $_ })
  $listing = & $Cli list @paths 2>&1
  $ids = @()
  foreach ($line in $listing) {
    if ($line -match '^(Convert|Tools): (.*)$') { $ids += ($Matches[2] -split ' ' | Where-Object { $_ }) }
  }
  Write-Host "== $label : $($ids.Count) tools"
  foreach ($id in $ids) {
    $n++
    $dir = Join-Path $work "$n"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $copies = @(foreach ($f in $group) { $t = Join-Path $dir $f; Copy-Item (Join-Path $Samples $f) $t; $t })
    $stdout = Join-Path $dir "_out.txt"; $stderr = Join-Path $dir "_err.txt"
    $argList = @("run", $id) + ($copies | ForEach-Object { '"' + $_ + '"' })
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process -FilePath $Cli -ArgumentList $argList -NoNewWindow -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $finished = $proc.WaitForExit($Timeout * 1000)
    $secs = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    if (!$finished) { try { $proc.Kill($true) } catch {} }
    $err = (Get-Content $stderr -ErrorAction SilentlyContinue) -join " / "
    $outs = Get-Content $stdout -ErrorAction SilentlyContinue | Where-Object { $_ -and (Test-Path $_) }
    $sizes = ($outs | ForEach-Object { "$(Split-Path $_ -Leaf) ($([math]::Round((Get-Item $_).Length / 1KB)) KB)" }) -join ", "
    $empty = $outs | Where-Object { (Get-Item $_).Length -eq 0 }
    if (!$finished) { $result = "TIMEOUT"; $failed++ }
    elseif ($proc.ExitCode -ne 0) { $result = "FAIL"; $failed++ }
    elseif ($empty) { $result = "EMPTY"; $failed++ }
    else { $result = "OK" }
    $message = if ($result -eq "OK") { if ($sizes) { $sizes } else { $err } } else { $err }
    if ($message.Length -gt 300) { $message = $message.Substring($message.Length - 300) }
    $message = $message -replace '\|', '/'
    $rows.Add("| $label | $id | $result | $secs | $message |")
    Write-Host "$result  $id  ($secs s)  $message"
  }
}
$rows.Insert(0, "Ran $n tools, $failed did not succeed.`n")
$rows | Set-Content -Encoding utf8 (Join-Path $Out "report.md")
Write-Host "Ran $n tools, $failed did not succeed."
