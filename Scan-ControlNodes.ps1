# Control Nodes scanner: reads names, sizes and dates on C: only. Never opens files.
# Writes two files next to this script. Changes nothing else.
$ErrorActionPreference = 'Stop'
$stamp = Get-Date -Format 'yyyy-MM-dd_HHmm'
$csv = New-Object IO.StreamWriter("$PSScriptRoot\baseline_$stamp.csv", $false, [Text.Encoding]::UTF8)
$csv.WriteLine('Type,Size,ModifiedUtc,Path')
$script:skipped = 0
$script:count = 0

function Scan([IO.DirectoryInfo]$dir, [int]$depth) {
    $total = [long]0
    $kids = New-Object Collections.Generic.List[object]
    try {
        foreach ($item in $dir.EnumerateFileSystemInfos()) {
            try {
                $isDir = $item -is [IO.DirectoryInfo]
                $size = [long]0
                if (-not $isDir) { $size = $item.Length }
                $type = if ($isDir) { 'folder' } else { 'file' }
                $csv.WriteLine(('{0},{1},{2:s},"{3}"' -f $type, $size, $item.LastWriteTimeUtc, $item.FullName))
                $script:count++
                if ($script:count % 5000 -eq 0) { Write-Host "$($script:count) items..." }
                # Links and junctions are listed but not followed, to avoid loops and other drives.
                $isLink = $item.Attributes -band [IO.FileAttributes]::ReparsePoint
                if ($isDir -and -not $isLink) { $node = Scan $item ($depth + 1); $size = $node.s }
                else { $node = @{ n = $item.Name; s = $size; d = [int]$isDir } }
                $total += $size
                if ($depth -lt 7) { $kids.Add($node) }
            } catch { $script:skipped++ }
        }
    } catch { $script:skipped++ }

    $result = @{ n = $dir.Name; s = $total; d = 1 }
    if ($kids.Count) {
        $sorted = @($kids | Sort-Object { $_.s } -Descending)
        $top = @($sorted | Select-Object -First 14)
        if ($sorted.Count -gt 14) {
            $rest = ($sorted | Select-Object -Skip 14 | ForEach-Object { $_.s } | Measure-Object -Sum).Sum
            $top += @{ n = "$($sorted.Count - 14) more items"; s = $rest; d = 0; more = 1 }
        }
        $result.k = $top
    }
    return $result
}

$tree = Scan (New-Object IO.DirectoryInfo 'C:\') 0
$csv.Close()
[IO.File]::WriteAllText("$PSScriptRoot\map_$stamp.json", ($tree | ConvertTo-Json -Depth 40 -Compress))
Write-Host "Done. $($script:count) items listed, $($script:skipped) could not be read."
