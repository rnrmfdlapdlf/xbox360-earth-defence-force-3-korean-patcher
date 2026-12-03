using Edf3Koreanizer.Core.Formats;
using Edf3Koreanizer.Patching;
using System.Web.Script.Serialization;

namespace Edf3Koreanizer.Patcher;

/// <summary>만들 결과물 형식. 여러 개를 함께 고를 수 있다.</summary>
[Flags]
internal enum OutputFormats
{
    None = 0,
    Iso = 1,
    God = 2,
    Xex = 4
}

/// <summary>진행률(0~100)과 상태 문구. AppendToLog가 true인 문구만 로그 창에 한 줄로 남긴다.</summary>
internal sealed record PatchProgress(int Percent, string Message, bool AppendToLog);

internal sealed record EnvironmentCheckResult(IReadOnlyList<string> Problems, int PatchFileCount)
{
    public bool IsValid => Problems.Count == 0;
}

internal sealed record PatchResult(IReadOnlyList<string> OutputPaths, string PatchVersion, int PatchFileCount);

internal sealed class PatchEngine
{
    private const string RequiredXexToolVersion = "XexTool v6.3";

    private readonly string _packageRoot;
    private readonly string _exisoPath;
    private readonly string _iso2GodPath;
    private readonly string _xexToolPath;
    private readonly string _manifestPath;

    public PatchEngine()
    {
        AssetRoot = Path.Combine(AppContext.BaseDirectory, "Assets");
        var toolRoot = Path.Combine(AssetRoot, "Tools");
        _packageRoot = Path.Combine(AssetRoot, "Patch");
        _exisoPath = Path.Combine(toolRoot, "exiso.exe");
        _iso2GodPath = Path.Combine(toolRoot, "iso2god.exe");
        _xexToolPath = Path.Combine(toolRoot, "xextool.exe");
        _manifestPath = Path.Combine(_packageRoot, "manifest.json");
    }

    public string AssetRoot { get; }

    /// <summary>프로그램과 함께 배포되는 도구(exiso, iso2god, xextool 6.3)와 패치 데이터를 확인한다.</summary>
    public async Task<EnvironmentCheckResult> ValidateEnvironmentAsync(CancellationToken cancellationToken = default)
    {
        var problems = new List<string>();

        if (!await ToolOutputContainsAsync(_exisoPath, new[] { "-v" }, "extract-xiso", cancellationToken))
        {
            problems.Add("ISO 도구(Assets\\Tools\\exiso.exe)를 확인할 수 없습니다.");
        }

        if (!await ToolOutputContainsAsync(_iso2GodPath, new[] { "--version" }, "iso2god", cancellationToken))
        {
            problems.Add("GOD 변환 도구(Assets\\Tools\\iso2god.exe)를 확인할 수 없습니다.");
        }

        if (!await ToolOutputContainsAsync(_xexToolPath, Array.Empty<string>(), RequiredXexToolVersion, cancellationToken))
        {
            problems.Add("XEX 도구(Assets\\Tools\\xextool.exe 6.3)를 확인할 수 없습니다.");
        }

        var patchFileCount = 0;
        try
        {
            var manifest = await LoadManifestAsync(cancellationToken);
            patchFileCount = GetPatchFileCount(manifest);
            if (manifest.FormatVersion != 1 || patchFileCount == 0)
            {
                problems.Add("패치 데이터(Assets\\Patch)가 올바르지 않습니다.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            problems.Add("패치 데이터(Assets\\Patch)를 읽을 수 없습니다.");
        }

        return new EnvironmentCheckResult(problems, patchFileCount);
    }

    public async Task<PatchResult> RunAsync(
        GameSource source,
        OutputFormats outputs,
        IProgress<PatchProgress> progress,
        CancellationToken cancellationToken)
    {
        if (outputs == OutputFormats.None)
        {
            throw new InvalidOperationException("출력 형식을 하나 이상 선택해 주세요.");
        }

        Stage(progress, 1, "패치 도구 확인 중...");
        var environment = await ValidateEnvironmentAsync(cancellationToken);
        if (!environment.IsValid)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, environment.Problems));
        }

        Stage(progress, 3, "원본 게임 확인 중...");
        if (!source.Exists())
        {
            throw new FileNotFoundException("선택한 원본 게임이 존재하지 않습니다.", source.Path);
        }

        if (source.Kind == GameSourceKind.Iso && new FileInfo(source.Path).Length < 1024 * 1024)
        {
            throw new InvalidDataException("ISO 파일의 크기가 올바르지 않습니다.");
        }

        var manifest = await LoadManifestAsync(cancellationToken);
        var tools = new DiscImageTools(_exisoPath, _iso2GodPath);

        var outputDirectory = source.OutputDirectory;
        var baseName = source.BaseName;
        var workName = baseName + "_patcher_work";
        var workRoot = GetAvailablePath(Path.Combine(outputDirectory, workName), string.Empty);
        var extractRoot = Path.Combine(workRoot, "disc");

        // ISO는 체크했을 때만 원본 옆에 남긴다. GOD만 만들 때는 작업 폴더 안에 임시로 만들고 함께 지운다.
        var wantIso = outputs.HasFlag(OutputFormats.Iso);
        var wantGod = outputs.HasFlag(OutputFormats.God);
        var wantXex = outputs.HasFlag(OutputFormats.Xex);
        var outputIsoPath = wantIso
            ? GetAvailablePath(Path.Combine(outputDirectory, baseName + "_repacked"), ".iso")
            : Path.Combine(workRoot, baseName + "_repacked.iso");
        var outputGodDirectory = wantGod ? GetAvailablePath(Path.Combine(outputDirectory, baseName + "_GOD"), string.Empty) : null;
        var outputXexDirectory = wantXex ? GetAvailablePath(Path.Combine(outputDirectory, baseName + "_XEX"), string.Empty) : null;

        try
        {
            Directory.CreateDirectory(extractRoot);
            await tools.PrepareExtractedGameAsync(
                source,
                workRoot,
                extractRoot,
                (percent, message, appendToLog) => progress.Report(new PatchProgress(percent, message, appendToLog)),
                cancellationToken);

            Stage(progress, 25, "일본판 XEX 확인 중...");
            await ValidateGameXexAsync(extractRoot, manifest.TitleId, cancellationToken);

            var patchFileCount = GetPatchFileCount(manifest);
            Stage(progress, 28, $"한글 패치 적용 중... (파일 {patchFileCount:N0}개)");
            var targets = FindPatchTargets(extractRoot, manifest);
            await VerifyAndApplyPatchesAsync(targets, manifest, progress, cancellationToken);

            var outputPaths = new List<string>();
            if (wantIso || wantGod)
            {
                Stage(progress, 80, "패치된 파일로 ISO 생성 중...");
                await tools.CreateIsoAsync(extractRoot, outputIsoPath, cancellationToken);
                if (wantIso)
                {
                    outputPaths.Add(outputIsoPath);
                }
            }

            if (wantGod)
            {
                Stage(progress, 88, "ISO를 GOD 형식으로 변환 중...");
                await tools.CreateGodAsync(outputIsoPath, outputGodDirectory!, cancellationToken);
                outputPaths.Add(outputGodDirectory!);
            }

            if (wantXex)
            {
                // 작업 폴더는 결과 폴더와 같은 드라이브에 있으므로 복사 없이 옮겨진다.
                Stage(progress, 97, "XEX 폴더 저장 중...");
                Directory.Move(extractRoot, outputXexDirectory!);
                outputPaths.Add(outputXexDirectory!);
            }

            Stage(progress, 99, "임시 작업 폴더 정리 중...");
            DeleteWorkDirectory(workRoot, outputDirectory, workName);

            Stage(progress, 100, "완료: " + string.Join(", ", outputPaths));
            return new PatchResult(outputPaths, manifest.PatchVersion, patchFileCount);
        }
        catch
        {
            // 중간에 실패하면 이번 실행에서 만든 작업 폴더와 덜 만들어진 결과물을 지우고, 오류는 그대로 알린다.
            Report(progress, 0, "오류가 발생해 임시 파일을 정리하는 중...");
            TryCleanUp(() => DeleteWorkDirectory(workRoot, outputDirectory, workName));
            if (wantIso)
            {
                TryCleanUp(() => File.Delete(outputIsoPath));
            }

            TryCleanUp(() => DeleteOutputDirectory(outputGodDirectory));
            TryCleanUp(() => DeleteOutputDirectory(outputXexDirectory));
            throw;
        }
    }

    private async Task<PatchManifest> LoadManifestAsync(CancellationToken cancellationToken)
    {
        using var stream = new FileStream(
            _manifestPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, true, 64 * 1024);
        cancellationToken.ThrowIfCancellationRequested();
        var json = await reader.ReadToEndAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var serializer = new JavaScriptSerializer
        {
            MaxJsonLength = int.MaxValue,
            RecursionLimit = 256
        };
        var manifest = serializer.Deserialize<PatchManifest>(json);
        return manifest ?? throw new InvalidDataException("패치 매니페스트가 비어 있습니다.");
    }

    private async Task ValidateGameXexAsync(
        string extractRoot,
        string expectedTitleId,
        CancellationToken cancellationToken)
    {
        // default.xex를 먼저 보고, 없으면 나머지 XEX를 차례로 확인한다.
        var candidates = Directory
            .EnumerateFiles(extractRoot, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).Equals(".xex", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => Path.GetFileName(path).Equals("default.xex", StringComparison.OrdinalIgnoreCase) ? 0 : 1);

        foreach (var candidate in candidates)
        {
            var result = await ProcessRunner.RunAsync(
                _xexToolPath,
                new[] { "-x", "t", "-x", "r", candidate },
                cancellationToken);
            if (result.ExitCode == 0 &&
                ContainsIgnoreCase(result.CombinedOutput, expectedTitleId))
            {
                return;
            }
        }

        throw new InvalidDataException("지원되는 지구방위군 3 일본판 XEX를 찾지 못했습니다.");
    }

    private static Dictionary<string, string> FindPatchTargets(
        string extractedRoot,
        PatchManifest manifest)
    {
        var wanted = new HashSet<string>(
            EnumeratePathIds(manifest),
            StringComparer.OrdinalIgnoreCase);
        var targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories))
        {
            var relativePath = GetRelativePath(extractedRoot, path);
            var pathId = PatchIdentity.FromRelativePath(relativePath);
            if (wanted.Contains(pathId))
            {
                if (targets.ContainsKey(pathId))
                {
                    throw new InvalidDataException("중복된 패치 대상이 발견되었습니다.");
                }

                targets.Add(pathId, path);
            }
        }

        if (targets.Count != wanted.Count)
        {
            throw new InvalidDataException(
                $"원본 파일 구성이 일치하지 않습니다. ({targets.Count}/{wanted.Count})");
        }

        return targets;
    }

    private async Task VerifyAndApplyPatchesAsync(
        Dictionary<string, string> targets,
        PatchManifest manifest,
        IProgress<PatchProgress> progress,
        CancellationToken cancellationToken)
    {
        var total = GetPatchFileCount(manifest);
        var completed = 0;
        var sizes = new CompressionTotals();

        foreach (var entry in manifest.TextFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetPath = targets[entry.PathId];
            await VerifySourceAsync(
                targetPath,
                entry.SourceLength,
                entry.SourceSha256,
                entry.PathId,
                cancellationToken);

            var source = await ReadAllBytesAsync(targetPath, cancellationToken);
            var document = SgoTextExtractor.Extract(source);
            var replacements = entry.Replacements.ToDictionary(
                replacement => replacement.NodeId,
                StringComparer.OrdinalIgnoreCase);
            var translations = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var sourceEntry in document.Entries)
            {
                var nodeId = PatchIdentity.FromNodePath(sourceEntry.NodePath);
                if (!replacements.TryGetValue(nodeId, out var replacement))
                {
                    continue;
                }

                var sourceTextHash = PatchIdentity.FromSourceText(sourceEntry.Source);
                if (!sourceTextHash.Equals(replacement.SourceSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"원문 해시 검증 실패 (ID {ShortId(entry.PathId)})");
                }

                translations[sourceEntry.NodePath] = replacement.Target;
            }

            if (translations.Count != entry.Replacements.Count)
            {
                throw new InvalidDataException($"텍스트 항목 검증 실패 (ID {ShortId(entry.PathId)})");
            }

            var result = SgoTextPatcher.Patch(source, translations).Data;
            await ReplaceWithVerifiedDataAsync(
                targetPath,
                result,
                entry.TargetLength,
                entry.TargetSha256,
                entry.PathId,
                cancellationToken);

            await RecompressSgslAsync(targetPath, sizes, cancellationToken);
            completed++;
            ReportPatchProgress(progress, completed, total, "텍스트");
        }

        foreach (var entry in manifest.FontMetadataFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetPath = targets[entry.PathId];
            await VerifySourceAsync(
                targetPath,
                entry.SourceLength,
                entry.SourceSha256,
                entry.PathId,
                cancellationToken);

            var source = await ReadAllBytesAsync(targetPath, cancellationToken);
            var result = FontMetadataPatch.Apply(source, entry);
            await ReplaceWithVerifiedDataAsync(
                targetPath,
                result,
                entry.TargetLength,
                entry.TargetSha256,
                entry.PathId,
                cancellationToken);

            await RecompressSgslAsync(targetPath, sizes, cancellationToken);
            completed++;
            ReportPatchProgress(progress, completed, total, "글꼴");
        }

        foreach (var entry in manifest.ImageDeltas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetPath = targets[entry.PathId];
            await VerifySourceAsync(
                targetPath,
                entry.SourceLength,
                entry.SourceSha256,
                entry.PathId,
                cancellationToken);

            var deltaPath = ResolvePackagePath(entry.DeltaFile);
            var temporaryPath = targetPath + ".edf3ko.tmp";
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            await Task.Run(
                () => BinaryDelta.Apply(targetPath, deltaPath, temporaryPath),
                cancellationToken);

            var targetHash = await HashUtility.ComputeSha256Async(temporaryPath, cancellationToken);
            var targetInfo = new FileInfo(temporaryPath);
            if (targetInfo.Length != entry.TargetLength ||
                !targetHash.Equals(entry.TargetSha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temporaryPath);
                throw new InvalidDataException($"패치 결과 검증 실패 (ID {ShortId(entry.PathId)})");
            }

            File.Replace(temporaryPath, targetPath, null);
            await RecompressSgslAsync(targetPath, sizes, cancellationToken);
            completed++;
            ReportPatchProgress(progress, completed, total, "이미지");
        }

        if (sizes.FileCount > 0)
        {
            Stage(
                progress,
                78,
                $"SGSL 압축 완료: 파일 {sizes.FileCount:N0}개, {FormatMegabytes(sizes.Before)} → {FormatMegabytes(sizes.After)}");
        }
    }

    /// <summary>압축으로 줄어든 크기를 로그에 남기기 위한 합계.</summary>
    private sealed class CompressionTotals
    {
        public int FileCount { get; set; }

        public long Before { get; set; }

        public long After { get; set; }
    }

    /// <summary>
    /// 패치 결과는 매니페스트 해시와 맞추기 위해 압축 없이(리터럴만) 저장된 SGSL이다.
    /// 해시 검증이 끝난 파일을 실제로 압축해서 원본 게임 파일과 비슷한 크기로 줄인다.
    /// 압축 결과는 SgslCodec.Compress 안에서 다시 풀어 원래 내용과 같은지 확인한다.
    /// </summary>
    private static async Task RecompressSgslAsync(
        string path,
        CompressionTotals totals,
        CancellationToken cancellationToken)
    {
        var stored = await ReadAllBytesAsync(path, cancellationToken);
        if (!SgslCodec.IsSgsl(stored))
        {
            return;
        }

        var compressed = await Task.Run(
            () => SgslCodec.Compress(SgslCodec.Decompress(stored)),
            cancellationToken);
        if (compressed.Length >= stored.Length)
        {
            return;
        }

        var temporaryPath = path + ".edf3ko.tmp";
        if (File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }

        await WriteAllBytesAsync(temporaryPath, compressed, cancellationToken);
        File.Replace(temporaryPath, path, null);
        totals.FileCount++;
        totals.Before += stored.Length;
        totals.After += compressed.Length;
    }

    private static string FormatMegabytes(long bytes) => $"{bytes / 1024.0 / 1024.0:N1}MB";

    private static async Task VerifySourceAsync(
        string path,
        long expectedLength,
        string expectedHash,
        string pathId,
        CancellationToken cancellationToken)
    {
        if (new FileInfo(path).Length != expectedLength)
        {
            throw new InvalidDataException($"원본 크기 검증 실패 (ID {ShortId(pathId)})");
        }

        var sourceHash = await HashUtility.ComputeSha256Async(path, cancellationToken);
        if (!sourceHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"원본 해시 검증 실패 (ID {ShortId(pathId)})");
        }
    }

    private static async Task ReplaceWithVerifiedDataAsync(
        string targetPath,
        byte[] data,
        long expectedLength,
        string expectedHash,
        string pathId,
        CancellationToken cancellationToken)
    {
        var temporaryPath = targetPath + ".edf3ko.tmp";
        if (File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }

        await WriteAllBytesAsync(temporaryPath, data, cancellationToken);
        var actualHash = await HashUtility.ComputeSha256Async(temporaryPath, cancellationToken);
        if (data.LongLength != expectedLength ||
            !actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temporaryPath);
            throw new InvalidDataException($"패치 결과 검증 실패 (ID {ShortId(pathId)})");
        }

        File.Replace(temporaryPath, targetPath, null);
    }

    private static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return File.ReadAllBytes(path);
        }, cancellationToken);

    private static Task WriteAllBytesAsync(
        string path,
        byte[] data,
        CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllBytes(path, data);
        }, cancellationToken);

    private static async Task<bool> ToolOutputContainsAsync(
        string executable,
        string[] arguments,
        string expectedText,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(executable))
        {
            return false;
        }

        try
        {
            var result = await ProcessRunner.RunAsync(executable, arguments, cancellationToken);
            return ContainsIgnoreCase(result.CombinedOutput, expectedText);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    private static string GetRelativePath(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullPath = Path.GetFullPath(path);
        var prefix = fullRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("패치 대상이 추출 폴더 밖에 있습니다.");
        }

        return fullPath.Substring(prefix.Length);
    }

    private static string ShortId(string value) =>
        value.Length <= 8 ? value : value.Substring(0, 8);

    private static bool ContainsIgnoreCase(string source, string value) =>
        source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

    // 패치 적용은 전체 진행률의 28%~78% 구간을 쓴다.
    private static void ReportPatchProgress(
        IProgress<PatchProgress> progress,
        int completed,
        int total,
        string kind)
    {
        var percent = 28 + 50 * completed / Math.Max(1, total);
        Report(progress, percent, $"한글 패치 적용 중... {kind} ({completed:N0}/{total:N0})");
    }

    private static IEnumerable<string> EnumeratePathIds(PatchManifest manifest)
    {
        foreach (var entry in manifest.TextFiles)
        {
            yield return entry.PathId;
        }

        foreach (var entry in manifest.FontMetadataFiles)
        {
            yield return entry.PathId;
        }

        foreach (var entry in manifest.ImageDeltas)
        {
            yield return entry.PathId;
        }
    }

    private static int GetPatchFileCount(PatchManifest manifest) =>
        manifest.TextFiles.Count + manifest.FontMetadataFiles.Count + manifest.ImageDeltas.Count;

    private string ResolvePackagePath(string relativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_packageRoot, relativePath));
        var root = Path.GetFullPath(_packageRoot) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            throw new InvalidDataException("패치 델타 파일이 없거나 경로가 올바르지 않습니다.");
        }

        return fullPath;
    }

    /// <summary>같은 이름이 이미 있으면 "_2", "_3"...을 붙여 비어 있는 경로를 고른다.</summary>
    private static string GetAvailablePath(string pathWithoutExtension, string extension)
    {
        var candidate = pathWithoutExtension + extension;
        var suffix = 2;
        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = $"{pathWithoutExtension}_{suffix}{extension}";
            suffix++;
        }

        return candidate;
    }

    /// <summary>
    /// 이번 실행에서 만든 작업 폴더만 지운다.
    /// 결과 폴더 바로 아래에 있고 이름이 예상한 형식일 때만 지워서, 다른 폴더를 지우는 일이 없게 한다.
    /// </summary>
    private static void DeleteWorkDirectory(string workRoot, string outputDirectory, string expectedName)
    {
        var workDirectory = new DirectoryInfo(Path.GetFullPath(workRoot));
        if (!workDirectory.Exists)
        {
            return;
        }

        var parent = workDirectory.Parent;
        var fullOutputDirectory = new DirectoryInfo(Path.GetFullPath(outputDirectory)).FullName;
        if (parent is null ||
            !parent.FullName.Equals(fullOutputDirectory, StringComparison.OrdinalIgnoreCase) ||
            !IsWorkDirectoryName(workDirectory.Name, expectedName))
        {
            throw new InvalidOperationException("임시 작업 폴더 위치가 예상과 달라 삭제하지 않았습니다: " + workDirectory.FullName);
        }

        EnsureNoReparsePoints(workDirectory.FullName);
        Directory.Delete(workDirectory.FullName, recursive: true);
    }

    private static bool IsWorkDirectoryName(string name, string expectedName)
    {
        if (name.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = expectedName + "_";
        return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
               name.Length > prefix.Length &&
               name.Substring(prefix.Length).All(char.IsDigit);
    }

    private static void DeleteOutputDirectory(string? directory)
    {
        if (directory is not null && Directory.Exists(directory))
        {
            EnsureNoReparsePoints(directory);
            Directory.Delete(directory, recursive: true);
        }
    }

    // 링크(재분석 지점)를 따라가 엉뚱한 곳을 지우지 않도록, 링크가 있으면 삭제를 멈춘다.
    private static void EnsureNoReparsePoints(string directoryPath)
    {
        if ((File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("폴더에 링크(재분석 지점)가 있어 안전하게 삭제할 수 없습니다: " + directoryPath);
        }

        foreach (var entry in Directory.GetFileSystemEntries(directoryPath))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("폴더에 링크(재분석 지점)가 있어 안전하게 삭제할 수 없습니다: " + entry);
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                EnsureNoReparsePoints(entry);
            }
        }
    }

    // 정리 중에 생긴 오류가 원래 오류를 가리지 않도록 삼킨다.
    private static void TryCleanUp(Action cleanUp)
    {
        try
        {
            cleanUp();
        }
        catch
        {
        }
    }

    private static void Stage(IProgress<PatchProgress> progress, int percent, string message) =>
        progress.Report(new PatchProgress(percent, message, true));

    private static void Report(IProgress<PatchProgress> progress, int percent, string message) =>
        progress.Report(new PatchProgress(percent, message, false));
}
