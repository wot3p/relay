<#
.SYNOPSIS
    Serves the Relay download website locally on http://127.0.0.1:4173 with full ZIP/Installer downloads.
#>
param(
    [int]$Port = 4173,
    [switch]$OpenBrowser
)

$ErrorActionPreference = "Stop"
$siteRoot = $PSScriptRoot
$distRoot = Join-Path (Split-Path -Parent $siteRoot) "dist"
$prefix = "http://127.0.0.1:$Port/"

$mimeTypes = @{
    ".html" = "text/html; charset=utf-8"
    ".css"  = "text/css; charset=utf-8"
    ".js"   = "application/javascript; charset=utf-8"
    ".svg"  = "image/svg+xml"
    ".png"  = "image/png"
    ".jpg"  = "image/jpeg"
    ".webp" = "image/webp"
    ".ico"  = "image/x-icon"
    ".json" = "application/json; charset=utf-8"
    ".zip"  = "application/zip"
    ".cmd"  = "application/octet-stream"
    ".ps1"  = "text/plain; charset=utf-8"
}

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add($prefix)
$listener.Start()
Write-Host "Relay download website running at $prefix (Press Ctrl+C to stop)"

if ($OpenBrowser) {
    Start-Process $prefix
}

try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $reqPath = [Uri]::UnescapeDataString($ctx.Request.Url.AbsolutePath)
        if ($reqPath -eq "/" -or [string]::IsNullOrWhiteSpace($reqPath)) {
            $reqPath = "/index.html"
        }

        $rel = $reqPath.TrimStart("/").Replace("/", [IO.Path]::DirectorySeparatorChar)
        if ($rel.StartsWith("dist" + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            $sub = $rel.Substring(5)
            $fullPath = [IO.Path]::GetFullPath((Join-Path $distRoot $sub))
            $allowedRoot = [IO.Path]::GetFullPath($distRoot)
        } else {
            $fullPath = [IO.Path]::GetFullPath((Join-Path $siteRoot $rel))
            $allowedRoot = [IO.Path]::GetFullPath($siteRoot)
        }

        if (-not $fullPath.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path $fullPath -PathType Leaf)) {
            $ctx.Response.StatusCode = 404
            $bytes = [Text.Encoding]::UTF8.GetBytes("404 Not Found")
            $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
            $ctx.Response.Close()
            continue
        }

        $ext = [IO.Path]::GetExtension($fullPath).ToLowerInvariant()
        $ctx.Response.ContentType = if ($mimeTypes.ContainsKey($ext)) { $mimeTypes[$ext] } else { "application/octet-stream" }
        if ($ext -in @(".zip", ".cmd")) {
            $fileName = [IO.Path]::GetFileName($fullPath)
            $ctx.Response.AddHeader("Content-Disposition", "attachment; filename=`"$fileName`"")
        }

        $fi = Get-Item $fullPath
        $ctx.Response.ContentLength64 = $fi.Length
        if ($ctx.Request.HttpMethod -eq "HEAD") {
            $ctx.Response.Close()
            continue
        }

        $fs = [IO.File]::OpenRead($fullPath)
        try {
            $fs.CopyTo($ctx.Response.OutputStream)
        } catch {
            # Ignore client disconnect / cancelled downloads cleanly
        } finally {
            $fs.Dispose()
            try { $ctx.Response.Close() } catch { }
        }
    }
} finally {
    $listener.Stop()
    $listener.Close()
}
