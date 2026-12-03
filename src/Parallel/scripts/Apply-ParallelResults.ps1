#Requires -Version 7
<#
.SYNOPSIS
  Gives parallel steps their real status in a Cucumber messages file, for reporters that do not read Ohirok markers.

.DESCRIPTION
  A parallel step is recorded as passed when it is queued; its result is logged later as an <ohirok-step> marker.
  This rewrites the testStepFinished of each queued step with that result and turns the markers into plain text.
  Run it after the tests and before the reporter. The Ohirok report does not need it.

.EXAMPLE
  pwsh Apply-ParallelResults.ps1 messages.ndjson messages.parallel.ndjson
#>
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$OutPath
)

$ErrorActionPreference = 'Stop'
$markerPattern = '(?s)<ohirok-step(?<attributes>[^>]*)>(?<message>.*?)</ohirok-step>'

function Get-Attribute([string]$attributes, [string]$name) {
    $match = [regex]::Match($attributes, "\b$name=`"([^`"]*)`"")
    if ($match.Success) { [System.Net.WebUtility]::HtmlDecode($match.Groups[1].Value) }
}

$lines = [IO.File]::ReadAllLines((Resolve-Path $Path))
$queued = @{}   # attempt + marker ref -> testStepId
$results = @{}  # attempt + testStepId -> result

foreach ($line in $lines) {
    if (-not $line.Contains('ohirok-step')) { continue }
    $attachment = ($line | ConvertFrom-Json).attachment
    if (-not $attachment) { continue }
    foreach ($marker in [regex]::Matches($attachment.body, $markerPattern)) {
        $attributes = $marker.Groups['attributes'].Value
        $key = "$($attachment.testCaseStartedId)|$(Get-Attribute $attributes 'ref')"
        $status = Get-Attribute $attributes 'status'
        if (-not $status) {
            if ($attachment.testStepId) { $queued[$key] = $attachment.testStepId }
        }
        elseif ($queued.ContainsKey($key)) {
            $results["$($attachment.testCaseStartedId)|$($queued[$key])"] = @{
                Status   = $status.ToUpperInvariant()
                Duration = [double](Get-Attribute $attributes 'duration')
                Error    = Get-Attribute $attributes 'error'
            }
        }
    }
}

$changed = 0
$output = foreach ($line in $lines) {
    if ($line.StartsWith('{"testStepFinished"')) {
        $event = $line | ConvertFrom-Json -DateKind String
        $finished = $event.testStepFinished
        $result = $results["$($finished.testCaseStartedId)|$($finished.testStepId)"]
        if ($result) {
            $finished.testStepResult.status = $result.Status
            $finished.testStepResult.duration = [pscustomobject]@{
                seconds = [long][math]::Floor($result.Duration / 1000)
                nanos   = [long](($result.Duration % 1000) * 1000000)
            }
            if ($result.Error) {
                $finished.testStepResult | Add-Member -Force -NotePropertyName message -NotePropertyValue $result.Error
            }
            $changed++
            $event | ConvertTo-Json -Compress -Depth 20
            continue
        }
    }
    elseif ($line.StartsWith('{"attachment"') -and $line.Contains('ohirok-step')) {
        $event = $line | ConvertFrom-Json -DateKind String
        $event.attachment.body = [regex]::Replace($event.attachment.body, $markerPattern,
            { param($m) [System.Net.WebUtility]::HtmlDecode($m.Groups['message'].Value) })
        $event | ConvertTo-Json -Compress -Depth 20
        continue
    }
    $line
}

[IO.File]::WriteAllLines($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutPath), [string[]]$output)
Write-Host "$changed parallel step result(s) applied -> $OutPath"
