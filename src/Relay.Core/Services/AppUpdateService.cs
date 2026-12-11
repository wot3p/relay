using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Relay.Core.Services;

public sealed record AppUpdateInfo(
    string VersionTag,
    Version ParsedVersion,
    string ReleaseTitle,
    string ReleaseNotes,
    string ReleasePageUrl,
    string DownloadUrl,
    string AssetFileName,
    long AssetSizeBytes,
    bool IsIncrementalAppOnly);

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    AppUpdateInfo? AvailableUpdate,
    string? ErrorMessage = null);

public sealed record UpdateDownloadProgress(
    long BytesDownloaded,
    long TotalBytes,
    double Fraction,
    string Stage);

/// <summary>
/// Checks GitHub Releases for newer Relay versions, streams the update archive with progress,
/// and spawns a detached PowerShell applier that preserves user settings/models and restarts Relay.
/// </summary>
public sealed class AppUpdateService
{
    public const string DefaultReleasesApiUrl = "https://api.github.com/repos/wot3p/relay/releases/latest";

    private readonly HttpClient _http;
    private readonly string _releasesApiUrl;

    public AppUpdateService(HttpClient http, string? releasesApiUrl = null)
    {
        _http = http;
        _releasesApiUrl = string.IsNullOrWhiteSpace(releasesApiUrl) ? DefaultReleasesApiUrl : releasesApiUrl;
    }

    public static bool HasBundledModels(string appDirectory)
    {
        var modelsRoot = Path.Combine(appDirectory, "models");
        return Directory.Exists(Path.Combine(modelsRoot, "ru-en")) &&
               Directory.Exists(Path.Combine(modelsRoot, "en-ru")) &&
               Directory.Exists(Path.Combine(modelsRoot, "ru-uk")) &&
               Directory.Exists(Path.Combine(modelsRoot, "uk-ru"));
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        Version currentVersion,
        string appDirectory,
        CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, _releasesApiUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            req.Headers.UserAgent.ParseAdd($"RelayDesktopTranslator/{NormalizeVersion(currentVersion)}");

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    IsUpdateAvailable: false,
                    CurrentVersion: NormalizeVersion(currentVersion),
                    AvailableUpdate: null,
                    ErrorMessage: $"GitHub API returned HTTP {(int)resp.StatusCode}.");
            }

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseReleaseJson(json, currentVersion, HasBundledModels(appDirectory));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                IsUpdateAvailable: false,
                CurrentVersion: NormalizeVersion(currentVersion),
                AvailableUpdate: null,
                ErrorMessage: ex.Message);
        }
    }

    public static UpdateCheckResult ParseReleaseJson(string json, Version currentVersion, bool preferIncrementalUpdate)
    {
        var current = NormalizeVersion(currentVersion);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        if (!TryParseTagVersion(tagName, out var remoteVersion))
        {
            return new UpdateCheckResult(false, current, null, $"Invalid release version tag: '{tagName}'.");
        }

        if (remoteVersion <= current)
        {
            return new UpdateCheckResult(false, current, null);
        }

        var releaseName = root.TryGetProperty("name", out var nameEl) && !string.IsNullOrWhiteSpace(nameEl.GetString())
            ? nameEl.GetString()!
            : tagName;
        var notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
        var htmlUrl = root.TryGetProperty("html_url", out var urlEl)
            ? urlEl.GetString() ?? "https://github.com/wot3p/relay/releases/latest"
            : "https://github.com/wot3p/relay/releases/latest";

        string? incrementalUrl = null, incrementalName = null;
        long incrementalSize = 0;
        string? portableUrl = null, portableName = null;
        long portableSize = 0;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var an) ? an.GetString() ?? string.Empty : string.Empty;
                var dl = asset.TryGetProperty("browser_download_url", out var ad) ? ad.GetString() ?? string.Empty : string.Empty;
                var size = asset.TryGetProperty("size", out var asz) && asz.TryGetInt64(out var s) ? s : 0L;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl) ||
                    !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (name.Contains("update", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("installer", StringComparison.OrdinalIgnoreCase))
                {
                    incrementalUrl = dl;
                    incrementalName = name;
                    incrementalSize = size;
                }
                else if (name.Contains("portable", StringComparison.OrdinalIgnoreCase))
                {
                    portableUrl = dl;
                    portableName = name;
                    portableSize = size;
                }
            }
        }

        var useIncremental = preferIncrementalUpdate && !string.IsNullOrWhiteSpace(incrementalUrl);
        var chosenUrl = useIncremental ? incrementalUrl : (portableUrl ?? incrementalUrl);
        var chosenName = useIncremental ? incrementalName : (portableName ?? incrementalName);
        var chosenSize = useIncremental ? incrementalSize : (portableUrl != null ? portableSize : incrementalSize);

        if (string.IsNullOrWhiteSpace(chosenUrl) || string.IsNullOrWhiteSpace(chosenName))
        {
            return new UpdateCheckResult(false, current, null, "Release has no downloadable Windows ZIP asset.");
        }

        var info = new AppUpdateInfo(
            VersionTag: tagName.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tagName : $"v{remoteVersion}",
            ParsedVersion: remoteVersion,
            ReleaseTitle: releaseName,
            ReleaseNotes: notes,
            ReleasePageUrl: htmlUrl,
            DownloadUrl: chosenUrl,
            AssetFileName: chosenName,
            AssetSizeBytes: chosenSize,
            IsIncrementalAppOnly: useIncremental);

        return new UpdateCheckResult(true, current, info);
    }

    public async Task<string> DownloadAndExtractUpdateAsync(
        AppUpdateInfo update,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var workRoot = Path.Combine(Path.GetTempPath(), "RelayUpdate", update.ParsedVersion.ToString(3));
        if (Directory.Exists(workRoot))
            Directory.Delete(workRoot, recursive: true);
        Directory.CreateDirectory(workRoot);

        var zipPath = Path.Combine(workRoot, update.AssetFileName);
        var stagingDir = Path.Combine(workRoot, "staging");

        using (var req = new HttpRequestMessage(HttpMethod.Get, update.DownloadUrl))
        {
            req.Headers.UserAgent.ParseAdd($"RelayDesktopTranslator/{update.ParsedVersion}");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            var totalBytes = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using var remoteStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var localStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            var buffer = new byte[81920];
            long downloaded = 0;
            int read;
            var lastReport = Environment.TickCount64;

            while ((read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await localStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                downloaded += read;

                var now = Environment.TickCount64;
                if (now - lastReport >= 120 || (totalBytes > 0 && downloaded >= totalBytes))
                {
                    lastReport = now;
                    var frac = totalBytes > 0 ? Math.Clamp((double)downloaded / totalBytes, 0.0, 1.0) : 0.0;
                    progress?.Report(new UpdateDownloadProgress(downloaded, totalBytes, frac, "downloading"));
                }
            }
        }

        ct.ThrowIfCancellationRequested();
        progress?.Report(new UpdateDownloadProgress(update.AssetSizeBytes, update.AssetSizeBytes, 1.0, "extracting"));

        await Task.Run(() => ZipFile.ExtractToDirectory(zipPath, stagingDir, overwriteFiles: true), ct).ConfigureAwait(false);

        var stagedExe = Path.Combine(stagingDir, "Relay.exe");
        if (!File.Exists(stagedExe))
            throw new InvalidDataException("Update package does not contain Relay.exe.");

        return stagingDir;
    }

    public static void LaunchUpdateApplier(string stagingDir, string targetAppDir, string newVersion, int currentProcessId)
    {
        var workRoot = Path.GetDirectoryName(stagingDir) ?? Path.GetTempPath();
        var scriptPath = Path.Combine(workRoot, "apply-update.ps1");

        var escapedStaging = EscapePsSingleQuoted(stagingDir);
        var escapedTarget = EscapePsSingleQuoted(targetAppDir.TrimEnd('\\', '/'));
        var escapedWorkRoot = EscapePsSingleQuoted(workRoot);
        var escapedVersion = EscapePsSingleQuoted(newVersion);

        var script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            $pidToWait = {{currentProcessId}}
            $staging = '{{escapedStaging}}'
            $target = '{{escapedTarget}}'
            $workRoot = '{{escapedWorkRoot}}'
            $newVersion = '{{escapedVersion}}'

            for ($i = 0; $i -lt 80; $i++) {
                if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 250
            }
            Start-Sleep -Milliseconds 350

            $preserveNames = @('relay.portable', 'Uninstall-Relay.ps1')
            Get-ChildItem -Path $staging -Recurse -File | ForEach-Object {
                $rel = $_.FullName.Substring($staging.Length).TrimStart('\', '/')
                if ($rel -like 'data\*' -or $rel -like 'data/*') { return }
                if ($preserveNames -contains $rel) { return }

                $dest = Join-Path $target $rel
                $destParent = Split-Path -Parent $dest
                if (-not (Test-Path $destParent)) {
                    New-Item -ItemType Directory -Force -Path $destParent | Out-Null
                }
                for ($retry = 0; $retry -lt 8; $retry++) {
                    try {
                        Copy-Item -LiteralPath $_.FullName -Destination $dest -Force -ErrorAction Stop
                        break
                    } catch {
                        Start-Sleep -Milliseconds 250
                    }
                }
            }

            $regKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RelayTranslator'
            if (Test-Path $regKey) {
                $loc = (Get-ItemProperty -Path $regKey -Name 'InstallLocation' -ErrorAction SilentlyContinue).InstallLocation
                if ($loc -and ($loc.TrimEnd('\') -ieq $target.TrimEnd('\'))) {
                    Set-ItemProperty -Path $regKey -Name 'DisplayVersion' -Value $newVersion -ErrorAction SilentlyContinue
                }
            }

            $exe = Join-Path $target 'Relay.exe'
            if (Test-Path $exe) {
                Start-Process -FilePath $exe -WorkingDirectory $target
            }

            Start-Sleep -Seconds 2
            Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };

        Process.Start(psi);
    }

    public static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        var cleaned = tag.Trim().TrimStart('v', 'V');
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0)
            cleaned = cleaned[..dashIdx];

        if (!Version.TryParse(cleaned, out var parsed) || parsed == null)
            return false;

        version = NormalizeVersion(parsed);
        return true;
    }

    public static Version NormalizeVersion(Version v) =>
        new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    private static string EscapePsSingleQuoted(string value) => value.Replace("'", "''");
}
