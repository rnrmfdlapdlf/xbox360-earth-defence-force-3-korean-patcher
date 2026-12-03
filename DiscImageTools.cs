namespace Edf3Koreanizer.Patcher;

/// <summary>
/// 원본 게임(ISO / XEX 폴더 / GOD)을 작업 폴더에 풀고, 패치된 폴더를 ISO / GOD로 다시 묶는다.
/// extract-xiso(exiso.exe)와 iso2god.exe를 실행하는 부분만 모아 두었다.
/// </summary>
internal sealed class DiscImageTools
{
    private readonly string _exisoPath;
    private readonly string _iso2GodPath;

    public DiscImageTools(string exisoPath, string iso2GodPath)
    {
        _exisoPath = exisoPath;
        _iso2GodPath = iso2GodPath;
    }

    /// <summary>
    /// 원본 게임을 extractRoot에 풀어 놓는다. 원본은 건드리지 않는다.
    /// GOD는 workRoot 안에 임시 ISO를 만든 뒤 풀고, 임시 ISO는 바로 지운다.
    /// report(진행률, 문구, 로그에 남길지)
    /// </summary>
    public async Task PrepareExtractedGameAsync(
        GameSource source,
        string workRoot,
        string extractRoot,
        Action<int, string, bool> report,
        CancellationToken cancellationToken)
    {
        switch (source.Kind)
        {
            case GameSourceKind.XexFolder:
                report(10, "원본 XEX 폴더 복사 중...", true);
                await Task.Run(() => CopyDirectory(source.Path, extractRoot, cancellationToken), cancellationToken);
                break;

            case GameSourceKind.God:
                report(6, "원본 GOD를 ISO로 복원 중...", true);
                var godIsoPath = Path.Combine(workRoot, "source_from_god.iso");
                await Task.Run(
                    () => GodImageReader.WriteIso(
                        source.GodDataDirectory!,
                        godIsoPath,
                        (done, total) => report(
                            6 + 8 * done / total,
                            $"GOD 데이터 읽는 중... ({done}/{total})",
                            false),
                        cancellationToken),
                    cancellationToken);
                await ExtractIsoAsync(godIsoPath, extractRoot, report, cancellationToken);
                File.Delete(godIsoPath);
                break;

            default:
                await ExtractIsoAsync(source.Path, extractRoot, report, cancellationToken);
                break;
        }

        if (!File.Exists(Path.Combine(extractRoot, "default.xex")))
        {
            throw new InvalidDataException("원본 게임에서 default.xex를 찾을 수 없습니다.");
        }
    }

    public async Task CreateIsoAsync(string extractRoot, string outputIsoPath, CancellationToken cancellationToken)
    {
        await RunToolAsync(
            _exisoPath,
            new[] { "-q", "-c", extractRoot, outputIsoPath },
            "ISO 생성",
            cancellationToken);

        if (!File.Exists(outputIsoPath) || new FileInfo(outputIsoPath).Length < 1024 * 1024)
        {
            throw new IOException("ISO 생성 결과가 올바르지 않습니다.");
        }
    }

    public async Task CreateGodAsync(string isoPath, string outputGodDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputGodDirectory);
        var threads = Math.Max(1, Math.Min(Environment.ProcessorCount, 8));
        await RunToolAsync(
            _iso2GodPath,
            new[] { "-j", threads.ToString(), isoPath, outputGodDirectory },
            "GOD 변환",
            cancellationToken);

        if (Directory.GetFiles(outputGodDirectory, "*", SearchOption.AllDirectories).Length == 0)
        {
            throw new IOException("GOD 변환 결과가 비어 있습니다.");
        }
    }

    private async Task ExtractIsoAsync(
        string isoPath,
        string extractRoot,
        Action<int, string, bool> report,
        CancellationToken cancellationToken)
    {
        report(15, "원본 ISO 해제 중...", true);
        await RunToolAsync(
            _exisoPath,
            new[] { "-q", "-d", extractRoot, "-x", isoPath },
            "ISO 해제",
            cancellationToken);
    }

    private static async Task RunToolAsync(
        string executable,
        string[] arguments,
        string displayName,
        CancellationToken cancellationToken)
    {
        var result = await ProcessRunner.RunAsync(executable, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            var message = result.CombinedOutput.Trim();
            if (message.Length > 500)
            {
                message = message.Substring(message.Length - 500);
            }

            throw new IOException(
                $"{displayName}에 실패했습니다. (exit code {result.ExitCode})" +
                (message.Length > 0 ? Environment.NewLine + message : string.Empty));
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var file in Directory.GetFiles(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(destinationDirectory, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.GetDirectories(sourceDirectory))
        {
            CopyDirectory(directory, Path.Combine(destinationDirectory, Path.GetFileName(directory)), cancellationToken);
        }
    }
}
