namespace Relay.Core.Providers.LocalOnnx;

public sealed record ModelDownloadProgress(
    string PairId,
    string CurrentFile,
    int FileIndex,
    int TotalFiles,
    long BytesDownloaded,
    long TotalBytes,
    double OverallFraction);

public sealed record InstalledModelInfo(
    MarianModelSpec Spec,
    bool IsInstalled,
    long SizeOnDiskBytes,
    string DirectoryPath);

public sealed class MarianModelManager
{
    private readonly Func<string> _modelsRootProvider;
    private readonly HttpClient _http;
    private readonly string _bundledModelsRoot;

    public MarianModelManager(Func<string> modelsRootProvider, HttpClient? httpClient = null)
    {
        _modelsRootProvider = modelsRootProvider;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("RelayDesktopTranslator/1.0");
        _bundledModelsRoot = Path.Combine(AppContext.BaseDirectory, "models");
    }

    public string ModelsRoot
    {
        get
        {
            var root = _modelsRootProvider();
            Directory.CreateDirectory(root);
            return root;
        }
    }

    public string? ResolveInstalledDirectory(MarianModelSpec spec)
    {
        var userDir = Path.Combine(ModelsRoot, spec.PairId);
        if (IsCompleteAt(userDir, spec))
            return userDir;

        var bundledDir = Path.Combine(_bundledModelsRoot, spec.PairId);
        if (IsCompleteAt(bundledDir, spec))
            return bundledDir;

        return null;
    }

    public bool IsInstalled(MarianModelSpec spec) => ResolveInstalledDirectory(spec) != null;

    public IReadOnlyList<InstalledModelInfo> ListModels()
    {
        var list = new List<InstalledModelInfo>(MarianModelCatalog.All.Count);
        foreach (var spec in MarianModelCatalog.All)
        {
            var dir = ResolveInstalledDirectory(spec);
            var installed = dir != null;
            var bytes = installed && dir != null ? ComputeDirectorySize(dir) : 0L;
            list.Add(new InstalledModelInfo(spec, installed, bytes, dir ?? Path.Combine(ModelsRoot, spec.PairId)));
        }
        return list;
    }

    public async Task<string> DownloadModelAsync(
        MarianModelSpec spec,
        IProgress<ModelDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var existing = ResolveInstalledDirectory(spec);
        if (existing != null)
            return existing;

        var targetDir = Path.Combine(ModelsRoot, spec.PairId);
        Directory.CreateDirectory(targetDir);
        Directory.CreateDirectory(Path.Combine(targetDir, "onnx"));

        var files = spec.RequiredFiles;
        for (int i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var relFile = files[i];
            var destPath = Path.Combine(targetDir, relFile.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
            {
                progress?.Report(new ModelDownloadProgress(
                    spec.PairId, relFile, i + 1, files.Count, 1, 1, (double)(i + 1) / files.Count));
                continue;
            }

            var partPath = destPath + ".part";
            var url = spec.BuildDownloadUrl(relFile);

            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var localStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    downloaded += read;

                    var fileFraction = totalBytes > 0 ? Math.Clamp((double)downloaded / totalBytes, 0.0, 1.0) : 0.5;
                    var overall = (i + fileFraction) / files.Count;
                    progress?.Report(new ModelDownloadProgress(
                        spec.PairId, relFile, i + 1, files.Count, downloaded, Math.Max(totalBytes, downloaded), overall));
                }
            }

            File.Move(partPath, destPath, overwrite: true);
        }

        return targetDir;
    }

    public void DeleteModel(MarianModelSpec spec)
    {
        var userDir = Path.Combine(ModelsRoot, spec.PairId);
        if (Directory.Exists(userDir))
            Directory.Delete(userDir, recursive: true);
    }

    private static bool IsCompleteAt(string directory, MarianModelSpec spec)
    {
        if (!Directory.Exists(directory))
            return false;

        foreach (var relFile in spec.RequiredFiles)
        {
            var full = Path.Combine(directory, relFile.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) && new FileInfo(full).Length > 0)
                continue;

            // Backward compatibility: accept legacy non-merged decoder if already downloaded
            if (relFile.EndsWith("decoder_model_merged_quantized.onnx", StringComparison.OrdinalIgnoreCase))
            {
                var legacy = Path.Combine(directory, "onnx", "decoder_model_quantized.onnx");
                if (File.Exists(legacy) && new FileInfo(legacy).Length > 0)
                    continue;
            }

            return false;
        }
        return true;
    }

    private static long ComputeDirectorySize(string directory)
    {
        try
        {
            return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch
        {
            return 0L;
        }
    }
}
