namespace Edf3Koreanizer.Patcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // 개발용 명령줄 모드: --patch <원본 ISO / XEX 폴더 / GOD 폴더> [iso,god,xex]
        // 더블클릭으로 실행하면 화면(MainForm)만 뜬다.
        if (args.Length is 2 or 3 && args[0].Equals("--patch", StringComparison.OrdinalIgnoreCase))
        {
            return RunPatchFromCommandLineAsync(args[1], args.Length == 3 ? args[2] : "iso")
                .GetAwaiter()
                .GetResult();
        }

        Application.Run(new MainForm());
        return 0;
    }

    private static async Task<int> RunPatchFromCommandLineAsync(string sourcePath, string formatList)
    {
        var source = GameSource.TryDetect(sourcePath);
        if (source is null)
        {
            Console.Error.WriteLine("지원하지 않는 원본입니다: " + sourcePath);
            return 2;
        }

        var outputs = OutputFormats.None;
        foreach (var name in formatList.Split(','))
        {
            outputs |= name.Trim().ToLowerInvariant() switch
            {
                "iso" => OutputFormats.Iso,
                "god" => OutputFormats.God,
                "xex" => OutputFormats.Xex,
                _ => OutputFormats.None
            };
        }

        try
        {
            var progress = new InlineProgress<PatchProgress>(update =>
            {
                if (update.AppendToLog)
                {
                    Console.WriteLine($"[{update.Percent,3}%] {update.Message}");
                }
            });
            var result = await new PatchEngine().RunAsync(source, outputs, progress, CancellationToken.None);
            foreach (var path in result.OutputPaths)
            {
                Console.WriteLine("OUTPUT=" + path);
            }

            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("오류: " + exception.Message);
            return 1;
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _action;

        public InlineProgress(Action<T> action)
        {
            _action = action;
        }

        public void Report(T value) => _action(value);
    }
}
