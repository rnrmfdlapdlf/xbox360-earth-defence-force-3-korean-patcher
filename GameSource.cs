namespace Edf3Koreanizer.Patcher;

internal enum GameSourceKind
{
    Iso,
    XexFolder,
    God
}

/// <summary>
/// 사용자가 넣은 원본 게임: ISO 파일, XEX 폴더(default.xex가 있는 폴더), GOD 폴더 중 하나.
/// </summary>
internal sealed class GameSource
{
    private const int GodSearchDepth = 4;

    private GameSource(
        GameSourceKind kind,
        string path,
        string? godDataDirectory,
        string outputDirectory,
        string baseName)
    {
        Kind = kind;
        Path = path;
        GodDataDirectory = godDataDirectory;
        OutputDirectory = outputDirectory;
        BaseName = baseName;
    }

    public GameSourceKind Kind { get; }

    /// <summary>ISO: ISO 파일 / XEX: default.xex가 있는 폴더 / GOD: 헤더 파일(예: 445007D3 폴더 안의 해시 이름 파일)</summary>
    public string Path { get; }

    /// <summary>GOD일 때만: Data0000... 이 들어 있는 폴더(헤더 파일 이름 + ".data")</summary>
    public string? GodDataDirectory { get; }

    /// <summary>결과물을 저장할 폴더(원본 옆)</summary>
    public string OutputDirectory { get; }

    /// <summary>결과물 이름 앞부분</summary>
    public string BaseName { get; }

    public string KindLabel => Kind switch
    {
        GameSourceKind.XexFolder => "XEX",
        GameSourceKind.God => "GOD",
        _ => "ISO"
    };

    /// <summary>화면에 보여 줄 이름: ISO는 파일 이름, XEX는 폴더 이름, GOD는 사용자가 넣은 폴더 이름.</summary>
    public string DisplayName => Kind == GameSourceKind.God ? BaseName : System.IO.Path.GetFileName(Path);

    public bool Exists() => Kind == GameSourceKind.XexFolder ? Directory.Exists(Path) : File.Exists(Path);

    public static GameSource? TryDetect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            if (File.Exists(path))
            {
                return DetectFromFile(System.IO.Path.GetFullPath(path));
            }

            if (Directory.Exists(path))
            {
                var fullPath = System.IO.Path.GetFullPath(path)
                    .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
                return DetectFromDirectory(fullPath);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static GameSource? DetectFromFile(string filePath)
    {
        if (System.IO.Path.GetExtension(filePath).Equals(".iso", StringComparison.OrdinalIgnoreCase))
        {
            return new GameSource(
                GameSourceKind.Iso,
                filePath,
                null,
                ParentOrCurrent(filePath),
                System.IO.Path.GetFileNameWithoutExtension(filePath));
        }

        // default.xex를 넣으면 그 파일이 있는 폴더를 XEX 폴더로 본다.
        if (System.IO.Path.GetFileName(filePath).Equals("default.xex", StringComparison.OrdinalIgnoreCase))
        {
            return CreateXexFolder(ParentOrCurrent(filePath));
        }

        // GOD 헤더 파일 옆에 "<헤더 이름>.data" 폴더가 있으면 GOD로 본다.
        return IsGodHeader(filePath) ? CreateGod(filePath, filePath) : null;
    }

    private static GameSource? DetectFromDirectory(string directoryPath)
    {
        if (File.Exists(System.IO.Path.Combine(directoryPath, "default.xex")))
        {
            return CreateXexFolder(directoryPath);
        }

        var godHeader = FindGodHeader(directoryPath, GodSearchDepth);
        return godHeader is null ? null : CreateGod(godHeader, directoryPath);
    }

    private static GameSource CreateXexFolder(string folderPath) =>
        new(
            GameSourceKind.XexFolder,
            folderPath,
            null,
            ParentOrCurrent(folderPath),
            StripSuffix(System.IO.Path.GetFileName(folderPath), "_XEX"));

    // 사용자가 게임을 어떻게 정리해 두었는지 알 수 없으므로,
    // 결과물은 항상 사용자가 넣은 폴더(또는 파일)와 같은 위치에, 그 이름으로 만든다.
    private static GameSource CreateGod(string headerPath, string inputPath) =>
        new(
            GameSourceKind.God,
            headerPath,
            headerPath + ".data",
            ParentOrCurrent(inputPath),
            StripSuffix(System.IO.Path.GetFileName(inputPath), "_GOD"));

    private static bool IsGodHeader(string filePath)
    {
        var dataDirectory = filePath + ".data";
        return Directory.Exists(dataDirectory) &&
               File.Exists(System.IO.Path.Combine(dataDirectory, "Data0000"));
    }

    private static string? FindGodHeader(string directoryPath, int depth)
    {
        foreach (var dataDirectory in Directory.GetDirectories(directoryPath, "*.data"))
        {
            var headerPath = dataDirectory.Substring(0, dataDirectory.Length - ".data".Length);
            if (File.Exists(headerPath) && IsGodHeader(headerPath))
            {
                return headerPath;
            }
        }

        if (depth <= 0)
        {
            return null;
        }

        foreach (var child in Directory.GetDirectories(directoryPath))
        {
            var found = FindGodHeader(child, depth - 1);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static string StripSuffix(string name, string suffix) =>
        name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? name.Substring(0, name.Length - suffix.Length)
            : name;

    private static string ParentOrCurrent(string path)
    {
        var parent = System.IO.Path.GetDirectoryName(path);
        return string.IsNullOrEmpty(parent) ? Environment.CurrentDirectory : parent!;
    }
}
