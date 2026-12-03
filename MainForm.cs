using System.Diagnostics;
using System.Drawing;

namespace Edf3Koreanizer.Patcher;

internal sealed class MainForm : Form
{
    private const string HomePageUrl = "https://rnrmfdlapdlf.github.io/xbox360-earth-defence-force-3-korean-patcher/";

    private readonly PatchEngine _engine = new();

    private Control _dropPanel = null!;
    private Label _sourceStatusLabel = null!;
    private Label _dataStatusLabel = null!;
    private ThemedCheckBox _outputIsoCheckBox = null!;
    private ThemedCheckBox _outputGodCheckBox = null!;
    private ThemedCheckBox _outputXexCheckBox = null!;
    private PadButton _patchButton = null!;
    private ThemedProgressBar _progressBar = null!;
    private TextBox _logBox = null!;

    private GameSource? _selectedSource;
    private bool _environmentReady;
    private bool _isPatching;
    private CancellationTokenSource? _patchCancellation;

    public MainForm()
    {
        UiTheme.LoadTitleFont(Path.Combine(_engine.AssetRoot, "Fonts", "title_Medium.ttf"));

        Text = "지구방위군 3 한글 패치";
        Font = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = UiTheme.Navy;
        ForeColor = UiTheme.Text;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(880, 560);
        MinimumSize = new Size(820, 560);
        AllowDrop = true;

        var root = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 3,
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 14, 16, 14),
            BackColor = BackColor
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 132F));

        _dropPanel = BuildDropPanel();
        root.Controls.Add(_dropPanel, 0, 0);
        root.Controls.Add(BuildRightColumn(), 1, 0);

        _progressBar = new ThemedProgressBar
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 4)
        };
        root.Controls.Add(_progressBar, 0, 1);
        root.SetColumnSpan(_progressBar, 2);

        var logPanel = new NotesPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _logBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Navy2,
            ForeColor = UiTheme.Text,
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = false,
            Text = "원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣고 [한글 패치] 버튼을 눌러 주세요."
        };
        logPanel.Controls.Add(_logBox);
        root.Controls.Add(logPanel, 0, 2);
        root.SetColumnSpan(logPanel, 2);

        // Dock 순서: 위쪽 막대를 먼저 붙이고, 본문(Fill)은 맨 앞으로 가져와 남은 공간을 채운다.
        Controls.Add(BuildTopBar());
        Controls.Add(root);
        root.BringToFront();

        // 모든 체크박스를 만든 뒤에 연결해야, 기본값을 넣을 때 아직 없는 컨트롤을 건드리지 않는다.
        foreach (var checkBox in new[] { _outputIsoCheckBox, _outputGodCheckBox, _outputXexCheckBox })
        {
            checkBox.CheckedChanged += (_, _) => UpdateControls();
        }

        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        Shown += async (_, _) => await CheckEnvironmentAsync();
        FormClosing += OnFormClosing;
        UpdateControls();
    }

    private Control BuildTopBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = UiTheme.Navy,
            Padding = new Padding(18, 0, 16, 2)
        };
        bar.Paint += (_, e) =>
        {
            using var line = new SolidBrush(UiTheme.Steel2);
            e.Graphics.FillRectangle(line, 0, bar.Height - 2, bar.Width, 2);
        };

        var brandTitle = new BrandTitle("지구방위군 3 한글패치", " v" + Application.ProductVersion)
        {
            Dock = DockStyle.Left,
            Width = 420,
            BackColor = bar.BackColor
        };
        bar.Controls.Add(brandTitle);

        var homePageButton = new PadButton("배포 사이트", UiTheme.LoadEmbeddedImage("btn-y.png"), 11F)
        {
            Size = new Size(150, 40),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        homePageButton.Click += OnHomePageButtonClick;
        bar.Controls.Add(homePageButton);
        bar.Resize += (_, _) => homePageButton.Location = new Point(
            bar.ClientSize.Width - bar.Padding.Right - homePageButton.Width,
            (bar.ClientSize.Height - bar.Padding.Bottom - homePageButton.Height) / 2);

        return bar;
    }

    private Control BuildDropPanel()
    {
        var panel = new GridPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 14, 12),
            Cursor = Cursors.Hand
        };

        var inner = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 5,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        };
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 10F));
        inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 10F));
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        panel.Controls.Add(inner);
        panel.Controls.Add(new BrassTitle("원본 게임"));

        var dropZone = new DropZone(
            "게임 파일을 여기에 드래그 & 드롭",
            "ISO 파일 · XEX 폴더 · GOD 폴더 지원 (클릭해서 파일 선택)")
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        inner.Controls.Add(dropZone, 0, 1);

        _sourceStatusLabel = CreateStatusLabel();
        inner.Controls.Add(_sourceStatusLabel, 0, 3);

        _dataStatusLabel = CreateStatusLabel();
        _dataStatusLabel.Text = "… 패치 데이터 확인 중";
        _dataStatusLabel.ForeColor = UiTheme.SubText;
        inner.Controls.Add(_dataStatusLabel, 0, 4);

        AttachDropHandlers(panel);
        return panel;
    }

    private Control BuildRightColumn()
    {
        var column = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 12),
            BackColor = BackColor
        };
        column.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        column.RowStyles.Add(new RowStyle(SizeType.Absolute, 74F));

        var optionsPanel = new GridPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 6,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        optionsPanel.Controls.Add(layout);
        optionsPanel.Controls.Add(new BrassTitle("출력 형식"));

        layout.Controls.Add(
            new SubHeading("여러 개를 함께 고를 수 있습니다") { Dock = DockStyle.Fill, Margin = new Padding(0) },
            0,
            1);

        // 출력 형식은 여러 개를 함께 고를 수 있다.
        _outputIsoCheckBox = CreateOutputCheckBox("ISO 파일");
        _outputIsoCheckBox.Checked = true;
        layout.Controls.Add(_outputIsoCheckBox, 0, 2);

        _outputGodCheckBox = CreateOutputCheckBox("GOD (Games on Demand)");
        layout.Controls.Add(_outputGodCheckBox, 0, 3);

        _outputXexCheckBox = CreateOutputCheckBox("XEX (폴더 추출형)");
        layout.Controls.Add(_outputXexCheckBox, 0, 4);

        column.Controls.Add(optionsPanel, 0, 0);

        _patchButton = new PadButton("한글 패치", UiTheme.LoadEmbeddedImage("btn-a.png"), 15F)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        _patchButton.Click += OnPatchButtonClick;
        column.Controls.Add(_patchButton, 0, 1);

        return column;
    }

    private ThemedCheckBox CreateOutputCheckBox(string text)
    {
        var checkBox = new ThemedCheckBox(text)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 0, 0, 0)
        };
        return checkBox;
    }

    private Label CreateStatusLabel() =>
        new()
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold, GraphicsUnit.Point),
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };

    private void AttachDropHandlers(Control control)
    {
        control.AllowDrop = true;
        control.Click += OnDropPanelClick;
        control.DragEnter += OnDragEnter;
        control.DragDrop += OnDragDrop;
        foreach (Control child in control.Controls)
        {
            AttachDropHandlers(child);
        }
    }

    private async Task CheckEnvironmentAsync()
    {
        try
        {
            var result = await _engine.ValidateEnvironmentAsync();
            _environmentReady = result.IsValid;
            if (result.IsValid)
            {
                _dataStatusLabel.Text = $"✅ 패치 데이터 · 도구 준비됨  —  파일 {result.PatchFileCount:N0}개";
                _dataStatusLabel.ForeColor = UiTheme.Radar;
            }
            else
            {
                _dataStatusLabel.Text = "❌ 패치 데이터 · 도구 확인 실패 (로그 참고)";
                _dataStatusLabel.ForeColor = UiTheme.Alert;
                foreach (var problem in result.Problems)
                {
                    AppendLog("오류: " + problem);
                }
            }
        }
        catch (Exception exception)
        {
            _environmentReady = false;
            _dataStatusLabel.Text = "❌ 패치 데이터 · 도구 확인 실패 (로그 참고)";
            _dataStatusLabel.ForeColor = UiTheme.Alert;
            AppendLog("오류: 환경 검사 실패 - " + exception.Message);
        }

        UpdateControls();
    }

    private void OnHomePageButtonClick(object? sender, EventArgs e)
    {
        try
        {
            Process.Start(HomePageUrl);
        }
        catch (Exception exception)
        {
            AppendLog("배포 사이트를 열 수 없습니다: " + HomePageUrl + " - " + exception.Message);
        }
    }

    private void OnDropPanelClick(object? sender, EventArgs e)
    {
        if (_isPatching)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "원본 게임 선택 (ISO 파일 / XEX는 default.xex / GOD는 헤더 파일)",
            Filter = "지원 파일 (*.iso; default.xex; GOD 헤더)|*.iso;default.xex;*.|ISO 파일 (*.iso)|*.iso|XEX (default.xex)|default.xex|모든 파일 (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SelectSource(new[] { dialog.FileName });
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = !_isPatching && HasSupportedSource(GetDroppedPaths(e))
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        var paths = GetDroppedPaths(e);
        if (_isPatching || paths is null)
        {
            return;
        }

        SelectSource(paths);
    }

    private static string[]? GetDroppedPaths(DragEventArgs e) =>
        e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? e.Data.GetData(DataFormats.FileDrop) as string[]
            : null;

    private static bool HasSupportedSource(string[]? paths) =>
        paths is not null && paths.Any(path => GameSource.TryDetect(path) is not null);

    private void SelectSource(IEnumerable<string> paths)
    {
        var source = paths.Select(GameSource.TryDetect).FirstOrDefault(found => found is not null);
        if (source is null)
        {
            SetLog("지원하는 원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣어 주세요.");
            return;
        }

        _selectedSource = source;
        _progressBar.Value = 0;
        SetLog($"원본 게임 [{source.KindLabel}] 준비됨: {source.Path}");
        UpdateControls();
    }

    private async void OnPatchButtonClick(object? sender, EventArgs e)
    {
        var source = _selectedSource;
        var outputs = GetSelectedOutputs();
        if (_isPatching || source is null || !source.Exists() || !_environmentReady || outputs == OutputFormats.None)
        {
            return;
        }

        _isPatching = true;
        _patchCancellation = new CancellationTokenSource();
        UpdateControls();
        _progressBar.Value = 0;
        SetLog("패치 실행 중...");

        var progress = new Progress<PatchProgress>(update =>
        {
            _progressBar.Value = update.Percent;
            if (update.AppendToLog)
            {
                AppendLog(update.Message);
            }
        });

        try
        {
            var result = await _engine.RunAsync(source, outputs, progress, _patchCancellation.Token);
            _progressBar.Value = 100;
            MessageBox.Show(
                this,
                "한글 패치가 완료되었습니다." + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, result.OutputPaths),
                "패치 완료",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            _progressBar.Value = 0;
            AppendLog("사용자가 작업을 취소했습니다.");
        }
        catch (Exception exception)
        {
            _progressBar.Value = 0;
            AppendLog("오류: " + exception.Message);
            if (exception is InvalidDataException)
            {
                AppendLog("패치하지 않은 지구방위군 3 일본판 원본 게임(ISO 파일 / XEX 폴더 / GOD 폴더)을 넣어 주세요.");
            }

            MessageBox.Show(this, exception.Message, "패치 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _patchCancellation.Dispose();
            _patchCancellation = null;
            _isPatching = false;
            UpdateControls();
        }
    }

    private OutputFormats GetSelectedOutputs()
    {
        var outputs = OutputFormats.None;
        if (_outputIsoCheckBox.Checked)
        {
            outputs |= OutputFormats.Iso;
        }

        if (_outputGodCheckBox.Checked)
        {
            outputs |= OutputFormats.God;
        }

        if (_outputXexCheckBox.Checked)
        {
            outputs |= OutputFormats.Xex;
        }

        return outputs;
    }

    private void UpdateControls()
    {
        if (_selectedSource is not null && _selectedSource.Exists())
        {
            _sourceStatusLabel.Text = $"✅ 원본 게임 [{_selectedSource.KindLabel}]  —  {_selectedSource.DisplayName}";
            _sourceStatusLabel.ForeColor = UiTheme.Radar;
        }
        else
        {
            _sourceStatusLabel.Text = "❌ (필수) 지구방위군 3 일본판 원본 게임 (ISO / XEX / GOD)";
            _sourceStatusLabel.ForeColor = UiTheme.Alert;
        }

        _dropPanel.Enabled = !_isPatching;
        _outputIsoCheckBox.Enabled = !_isPatching;
        _outputGodCheckBox.Enabled = !_isPatching;
        _outputXexCheckBox.Enabled = !_isPatching;
        _patchButton.Enabled = !_isPatching &&
                               _environmentReady &&
                               _selectedSource is not null &&
                               _selectedSource.Exists() &&
                               GetSelectedOutputs() != OutputFormats.None;
    }

    private void SetLog(string message)
    {
        _logBox.Text = message;
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
    }

    private void AppendLog(string message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        if (_logBox.TextLength > 0)
        {
            _logBox.AppendText(Environment.NewLine);
        }

        _logBox.AppendText(message);
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_isPatching)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            "현재 패치 작업을 취소하시겠습니까?",
            Text,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (answer == DialogResult.Yes)
        {
            _patchCancellation?.Cancel();
            AppendLog("취소 요청을 보냈습니다. 정리가 끝나면 창을 닫을 수 있습니다.");
        }

        e.Cancel = true;
    }
}
