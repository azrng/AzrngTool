namespace AzrngTools.Services;

/// <summary>为一次 Markdown 导出预留名称，先生成正文和配图，再一起发布到目标目录。</summary>
internal sealed class MarkdownExportOutput : IDisposable
{
    private readonly FileStream _reservation;
    private readonly string _stagingDirectory;
    private readonly bool _overwrite;

    private MarkdownExportOutput(string path, string assetsName, FileStream reservation, bool overwrite)
    {
        FilePath = path;
        AssetsName = assetsName;
        _reservation = reservation;
        _overwrite = overwrite;
        _stagingDirectory = Path.Combine(Path.GetDirectoryName(path)!, $".azrng-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_stagingDirectory);
    }

    public string FilePath { get; }
    public string AssetsName { get; }
    public string StagedAssets => Path.Combine(_stagingDirectory, AssetsName);

    public static MarkdownExportOutput Reserve(string requestedPath, bool overwrite)
    {
        var path = Path.GetFullPath(requestedPath);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var stem = Path.GetFileNameWithoutExtension(path);
        for (var index = 0; ; index++)
        {
            var name = index == 0 ? stem : $"{stem}({index})";
            var candidate = Path.Combine(directory, name + Path.GetExtension(path));
            var assetsName = name + ".assets";
            if (!overwrite && (Path.Exists(candidate) || Path.Exists(Path.Combine(directory, assetsName))))
            {
                continue;
            }

            // CreateNew 跨进程占名。锁文件由系统随句柄关闭删除，避免抢占其他导出的目标。
            var lockPath = candidate + ".azrng-lock";
            FileStream reservation;
            try
            {
                reservation = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    1, FileOptions.DeleteOnClose);
            }
            catch (IOException ex) when (!overwrite && (Path.Exists(lockPath) || (ex.HResult & 0xffff) is 32 or 80 or 183))
            {
                continue;
            }

            try
            {
                if (!overwrite && (Path.Exists(candidate) || Path.Exists(Path.Combine(directory, assetsName))))
                {
                    reservation.Dispose();
                    continue;
                }

                // 系统保存对话框只确认覆盖正文。已有配图可能经过编辑，另选目录供新正文引用。
                for (var suffix = 1; overwrite && Path.Exists(Path.Combine(directory, assetsName)); suffix++)
                {
                    assetsName = $"{name}({suffix}).assets";
                }

                return new MarkdownExportOutput(candidate, assetsName, reservation, overwrite);
            }
            catch
            {
                reservation.Dispose();
                throw;
            }
        }
    }

    public void Publish(string markdown, CancellationToken cancellationToken)
    {
        var stagedFile = Path.Combine(_stagingDirectory, "document.md");
        File.WriteAllText(stagedFile, markdown);
        cancellationToken.ThrowIfCancellationRequested();

        var destinationAssets = Path.Combine(Path.GetDirectoryName(FilePath)!, AssetsName);
        var hasImages = Directory.Exists(StagedAssets);
        if (hasImages)
        {
            Directory.Move(StagedAssets, destinationAssets);
        }
        try
        {
            File.Move(stagedFile, FilePath, _overwrite);
        }
        catch
        {
            if (hasImages)
            {
                Directory.Move(destinationAssets, StagedAssets);
            }
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_stagingDirectory, recursive: true);
        }
        finally
        {
            _reservation.Dispose();
        }
    }
}
