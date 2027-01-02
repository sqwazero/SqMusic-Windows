$errorActionPreference = 'Stop'
$file = Join-Path (Get-Location) $env:EXPORT_FILE
$manifestName = $env:EXPORT_MANIFEST
if (!(Test-Path $file)) { throw "Export input not found: $file" }
$item = Get-Item $file
$pointer = @{
    name = $item.Name
    length = $item.Length
    sha256 = (Get-FileHash $file -Algorithm SHA256).Hash
    skipped = $false
    chunks = @()
}
if ($item.Length -gt 130000000) {
    $pointer.skipped = $true
    $pointer.reason = 'File exceeds the delivery size limit'
} else {
    $bytes = [IO.File]::ReadAllBytes($file)
    $chunkSize = 4 * 1024 * 1024
    $chunks = @()
    for ($offset = 0; $offset -lt $bytes.Length; $offset += $chunkSize) {
        $length = [Math]::Min($chunkSize, $bytes.Length - $offset)
        $chunk = [byte[]]::new($length)
        [Array]::Copy($bytes, $offset, $chunk, 0, $length)
        $payload = @{ content = [Convert]::ToBase64String($chunk); encoding = 'base64' } | ConvertTo-Json -Compress
        $body = Join-Path $env:RUNNER_TEMP ("sqmusic-chunk-" + [guid]::NewGuid().ToString('N') + '.json')
        [IO.File]::WriteAllText($body, $payload, [Text.Encoding]::ASCII)
        $response = & curl.exe --fail -sS -X POST `
            -H "Authorization: Bearer $env:GH_TOKEN" `
            -H 'Accept: application/vnd.github+json' `
            -H 'Content-Type: application/json' `
            --data-binary "@$body" `
            "https://api.github.com/repos/$env:GITHUB_REPOSITORY/git/blobs"
        if ($LASTEXITCODE -ne 0) { throw "Git blob creation failed for chunk at $offset" }
        $obj = $response | ConvertFrom-Json
        if (!$obj.sha) { throw "Git blob response did not contain a SHA: $response" }
        $chunks += [pscustomobject]@{ sha = $obj.sha; length = $length }
        Write-Host "Exported chunk $($chunks.Count) at $offset ($length bytes)"
    }
    $pointer.chunks = $chunks
}
$pointerJson = $pointer | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText($manifestName, $pointerJson, [Text.Encoding]::UTF8)
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
git add $manifestName
git commit -m "Export $($item.Name)"
git push origin 'HEAD:arena/87409f15-sqmusic-windows'
