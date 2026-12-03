using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Edf3Koreanizer.Patcher;

/// <summary>
/// 배포 페이지(남색 배경 + 붉은 격자 패널 + 황동 제목 띠 + 강철 버튼)와 같은 느낌을 내기 위한 색과 글꼴.
/// 색 값은 배포 페이지 CSS 변수(--navy, --steel, --cyan, --brass, --radar ...)를 그대로 옮겼다.
/// </summary>
internal static class UiTheme
{
    public static readonly Color Navy = Color.FromArgb(7, 17, 29);
    public static readonly Color Navy2 = Color.FromArgb(13, 31, 51);
    public static readonly Color Steel = Color.FromArgb(93, 127, 153);
    public static readonly Color Steel2 = Color.FromArgb(45, 68, 88);
    public static readonly Color Cyan = Color.FromArgb(127, 211, 255);
    public static readonly Color Brass = Color.FromArgb(201, 162, 74);
    public static readonly Color BrassSoft = Color.FromArgb(240, 217, 150);
    public static readonly Color BrassDark = Color.FromArgb(74, 55, 19);
    public static readonly Color PanelTop = Color.FromArgb(42, 13, 16);
    public static readonly Color PanelBottom = Color.FromArgb(23, 7, 9);
    public static readonly Color Grid = Color.FromArgb(41, 214, 60, 60);
    public static readonly Color Radar = Color.FromArgb(70, 224, 122);
    public static readonly Color Alert = Color.FromArgb(255, 74, 61);
    public static readonly Color Text = Color.FromArgb(238, 244, 250);
    public static readonly Color SubText = Color.FromArgb(169, 188, 204);

    /// <summary>격자 패널의 대표 바탕색(그라데이션 가운데 색).</summary>
    public static readonly Color PanelFill = Color.FromArgb(33, 10, 13);

    private static PrivateFontCollection? _titleFonts;

    /// <summary>배포 페이지 제목 글꼴(경기천년제목)과 같은 Assets\Fonts\title_Medium.ttf를 쓴다.</summary>
    public static void LoadTitleFont(string fontPath)
    {
        if (_titleFonts is not null || !File.Exists(fontPath))
        {
            return;
        }

        try
        {
            var fonts = new PrivateFontCollection();
            fonts.AddFontFile(fontPath);
            if (fonts.Families.Length > 0)
            {
                _titleFonts = fonts;
            }
        }
        catch
        {
            _titleFonts = null;
        }
    }

    public static Font TitleFont(float size) =>
        _titleFonts is not null
            ? new Font(_titleFonts.Families[0], size, FontStyle.Regular, GraphicsUnit.Point)
            : new Font("Malgun Gothic", size, FontStyle.Bold, GraphicsUnit.Point);

    public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
    {
        var diameter = Math.Min(radius * 2F, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0F)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180F, 90F);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 90F);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0F, 90F);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90F, 90F);
        path.CloseFigure();
        return path;
    }

    // 제목 글꼴은 힌팅을 쓰면 획이 깨져 보여서, 격자 맞춤 없이 부드럽게만 그린다.
    public static void PrepareGraphics(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    public static Color Mix(Color from, Color to, float amount) =>
        Color.FromArgb(
            (int)(from.R + (to.R - from.R) * amount),
            (int)(from.G + (to.G - from.G) * amount),
            (int)(from.B + (to.B - from.B) * amount));

    /// <summary>배포 페이지의 레이더 아이콘(#i-radar): 바깥 고리, 안쪽 고리, 십자선.</summary>
    public static void DrawRadarIcon(Graphics graphics, RectangleF bounds, Color color)
    {
        var unit = Math.Min(bounds.Width, bounds.Height) / 24F;
        var centerX = bounds.Left + bounds.Width / 2F;
        var centerY = bounds.Top + bounds.Height / 2F;
        using var pen = new Pen(color, 2F * unit);
        graphics.DrawEllipse(pen, centerX - 9F * unit, centerY - 9F * unit, 18F * unit, 18F * unit);
        graphics.DrawEllipse(pen, centerX - 4F * unit, centerY - 4F * unit, 8F * unit, 8F * unit);
        using var brush = new SolidBrush(color);
        graphics.FillRectangle(brush, centerX - unit, centerY - 9F * unit, 2F * unit, 18F * unit);
        graphics.FillRectangle(brush, centerX - 9F * unit, centerY - unit, 18F * unit, 2F * unit);
    }

    /// <summary>실행 파일 안에 넣어 둔 그림(Resources\*.png)을 읽는다.</summary>
    public static Image? LoadEmbeddedImage(string name)
    {
        using var stream = typeof(UiTheme).Assembly.GetManifestResourceStream("Edf3Koreanizer.Patcher." + name);
        if (stream is null)
        {
            return null;
        }

        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }
}

/// <summary>
/// 배포 페이지의 .panel: 강철 테두리, 붉은 격자 무늬, 위쪽 양 끝의 황동 고정쇠.
/// </summary>
internal sealed class GridPanel : Panel
{
    private const int RivetDepth = 6;
    private const float Radius = 4F;
    private const int GridStep = 22;

    public GridPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        BackColor = UiTheme.PanelFill;
        Padding = new Padding(16, 16 + RivetDepth, 16, 14);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var outside = Parent?.BackColor ?? UiTheme.Navy;
        e.Graphics.Clear(outside);
        UiTheme.PrepareGraphics(e.Graphics);

        var body = new RectangleF(1F, RivetDepth, Width - 3F, Height - RivetDepth - 2F);
        using (var bodyPath = UiTheme.RoundedRectangle(body, Radius))
        {
            using (var fill = new LinearGradientBrush(body, UiTheme.PanelTop, UiTheme.PanelBottom, LinearGradientMode.Vertical))
            {
                e.Graphics.FillPath(fill, bodyPath);
            }

            // 격자는 패널 모양 안에만 그린다.
            var oldClip = e.Graphics.Clip;
            e.Graphics.SetClip(bodyPath);
            e.Graphics.SmoothingMode = SmoothingMode.None;
            using (var gridPen = new Pen(UiTheme.Grid, 1F))
            {
                for (var x = (int)body.Left + GridStep; x < body.Right; x += GridStep)
                {
                    e.Graphics.DrawLine(gridPen, x, body.Top, x, body.Bottom);
                }

                for (var y = (int)body.Top + GridStep; y < body.Bottom; y += GridStep)
                {
                    e.Graphics.DrawLine(gridPen, body.Left, y, body.Right, y);
                }
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clip = oldClip;

            // 안쪽 하늘색 테두리(희미하게) + 바깥 강철 테두리.
            var inner = RectangleF.Inflate(body, -3F, -3F);
            using (var innerPath = UiTheme.RoundedRectangle(inner, Radius - 1F))
            using (var innerPen = new Pen(Color.FromArgb(31, UiTheme.Cyan), 2F))
            {
                e.Graphics.DrawPath(innerPen, innerPath);
            }

            using var border = new Pen(UiTheme.Steel, 2F);
            e.Graphics.DrawPath(border, bodyPath);
        }

        DrawRivet(e.Graphics, 10F);
        DrawRivet(e.Graphics, Width - 26F);
    }

    private static void DrawRivet(Graphics graphics, float left)
    {
        var bounds = new RectangleF(left, 0F, 16F, 10F);
        using var path = UiTheme.RoundedRectangle(bounds, 2F);
        using var brush = new LinearGradientBrush(bounds, UiTheme.BrassSoft, UiTheme.BrassDark, LinearGradientMode.Vertical);
        var blend = new ColorBlend
        {
            Colors = new[] { UiTheme.BrassSoft, UiTheme.Brass, UiTheme.BrassDark },
            Positions = new[] { 0F, 0.55F, 1F }
        };
        brush.InterpolationColors = blend;
        graphics.FillPath(brush, path);
        using var edge = new Pen(Color.Black, 1F);
        graphics.DrawPath(edge, path);
    }
}

/// <summary>배포 페이지의 .section-title: 레이더 아이콘이 붙은 황동 테두리의 알약 모양 제목.</summary>
internal sealed class BrassTitle : Control
{
    public BrassTitle(string text)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Text = text;
        Font = UiTheme.TitleFont(12.5F);
        ForeColor = UiTheme.Text;
        Height = 36;
        Dock = DockStyle.Top;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.PrepareGraphics(e.Graphics);

        var textSize = e.Graphics.MeasureString(Text, Font);
        var iconSize = 18F;
        var width = Math.Min(Width - 4F, 22F + iconSize + 8F + textSize.Width + 22F);
        var pill = new RectangleF(2F, 2F, width, Height - 5F);
        var radius = pill.Height / 2F;

        using (var outerPath = UiTheme.RoundedRectangle(RectangleF.Inflate(pill, 1.5F, 1.5F), radius + 1.5F))
        using (var outerPen = new Pen(UiTheme.BrassDark, 2F))
        {
            e.Graphics.DrawPath(outerPen, outerPath);
        }

        using (var path = UiTheme.RoundedRectangle(pill, radius))
        {
            using (var fill = new LinearGradientBrush(pill, Color.FromArgb(42, 26, 16), Color.FromArgb(13, 8, 6), LinearGradientMode.Vertical))
            {
                e.Graphics.FillPath(fill, path);
            }

            using var border = new Pen(UiTheme.Brass, 2.5F);
            e.Graphics.DrawPath(border, path);
        }

        var iconBounds = new RectangleF(pill.Left + 18F, pill.Top + (pill.Height - iconSize) / 2F, iconSize, iconSize);
        UiTheme.DrawRadarIcon(e.Graphics, iconBounds, UiTheme.Radar);

        using var textBrush = new SolidBrush(ForeColor);
        var textTop = pill.Top + (pill.Height - textSize.Height) / 2F + 1F;
        e.Graphics.DrawString(Text, Font, textBrush, iconBounds.Right + 8F, textTop);
    }
}

/// <summary>배포 페이지의 .feature h3: 레이더 아이콘 + 하늘색 소제목.</summary>
internal sealed class SubHeading : Control
{
    public SubHeading(string text)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Text = text;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        Font = UiTheme.TitleFont(11.5F);
        ForeColor = UiTheme.Cyan;
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.PrepareGraphics(e.Graphics);
        var iconSize = 17F;
        UiTheme.DrawRadarIcon(e.Graphics, new RectangleF(0F, (Height - iconSize) / 2F, iconSize, iconSize), UiTheme.Radar);
        var textSize = e.Graphics.MeasureString(Text, Font);
        using var brush = new SolidBrush(ForeColor);
        e.Graphics.DrawString(Text, Font, brush, iconSize + 7F, (Height - textSize.Height) / 2F + 1F);
    }
}

/// <summary>상단 막대 왼쪽의 레이더 아이콘 + "지구방위군 3 한글패치" + 버전.</summary>
internal sealed class BrandTitle : Control
{
    private readonly Font _versionFont;

    public BrandTitle(string title, string version)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Text = title;
        Version = version;
        Font = UiTheme.TitleFont(15F);
        _versionFont = UiTheme.TitleFont(9.5F);
        ForeColor = UiTheme.Cyan;
    }

    public string Version { get; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _versionFont.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        UiTheme.PrepareGraphics(e.Graphics);

        var iconSize = 24F;
        UiTheme.DrawRadarIcon(e.Graphics, new RectangleF(0F, (Height - iconSize) / 2F, iconSize, iconSize), UiTheme.Radar);

        var x = iconSize + 10F;
        var titleSize = e.Graphics.MeasureString(Text, Font);
        var titleTop = (Height - titleSize.Height) / 2F + 1F;
        using (var titleBrush = new SolidBrush(ForeColor))
        {
            e.Graphics.DrawString(Text, Font, titleBrush, x, titleTop);
        }

        if (!string.IsNullOrEmpty(Version))
        {
            // 버전은 제목 글자 아래쪽 줄에 맞춰 작게 붙인다.
            var versionSize = e.Graphics.MeasureString(Version, _versionFont);
            var versionTop = titleTop + titleSize.Height - versionSize.Height - 2F;
            using var versionBrush = new SolidBrush(UiTheme.SubText);
            e.Graphics.DrawString(Version, _versionFont, versionBrush, x + titleSize.Width, versionTop);
        }
    }
}

/// <summary>배포 페이지의 .pad-btn: 엑스박스 버튼 그림이 붙은 강철색 버튼.</summary>
internal sealed class PadButton : Control
{
    private readonly Image? _badge;
    private bool _hovering;
    private bool _pressing;

    public PadButton(string text, Image? badge, float fontSize)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint |
            ControlStyles.Selectable,
            true);
        Text = text;
        _badge = badge;
        Font = UiTheme.TitleFont(fontSize);
        ForeColor = UiTheme.Text;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _badge?.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovering = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovering = false;
        _pressing = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressing = true;
            Focus();
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressing = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
        {
            OnClick(EventArgs.Empty);
        }

        base.OnKeyUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var outside = Parent?.BackColor ?? UiTheme.Navy;
        e.Graphics.Clear(outside);
        UiTheme.PrepareGraphics(e.Graphics);

        // 마우스를 올리면 배포 페이지처럼 살짝 위로 뜬다.
        var lift = Enabled && _hovering && !_pressing ? 0F : 2F;
        var body = new RectangleF(1F, lift, Width - 3F, Height - 5F);

        if (Enabled && !_pressing)
        {
            var shadow = body;
            shadow.Offset(0F, 3F);
            using var shadowPath = UiTheme.RoundedRectangle(shadow, 4F);
            using var shadowBrush = new SolidBrush(Color.FromArgb(110, 0, 0, 0));
            e.Graphics.FillPath(shadowBrush, shadowPath);
        }

        var top = Enabled ? UiTheme.Steel2 : Color.FromArgb(40, 46, 52);
        var bottom = Enabled ? Color.FromArgb(15, 28, 40) : Color.FromArgb(22, 26, 30);
        using (var path = UiTheme.RoundedRectangle(body, 4F))
        {
            using (var fill = new LinearGradientBrush(body, top, bottom, LinearGradientMode.Vertical))
            {
                e.Graphics.FillPath(fill, path);
            }

            var borderColor = !Enabled
                ? Color.FromArgb(70, 80, 90)
                : _hovering || Focused ? UiTheme.Cyan : UiTheme.Steel;
            using var border = new Pen(borderColor, 2F);
            e.Graphics.DrawPath(border, path);
        }

        // 위쪽 안쪽의 밝은 선(.pad-btn의 inset 0 2px rgba(255,255,255,.12)).
        using (var highlight = new Pen(Color.FromArgb(Enabled ? 31 : 10, Color.White), 2F))
        {
            e.Graphics.DrawLine(highlight, body.Left + 4F, body.Top + 3F, body.Right - 4F, body.Top + 3F);
        }

        var textSize = e.Graphics.MeasureString(Text, Font);
        var badgeSize = _badge is null ? 0F : Math.Min(body.Height * 0.62F, 34F);
        var gap = _badge is null ? 0F : 10F;
        var contentWidth = badgeSize + gap + textSize.Width;
        var left = body.Left + (body.Width - contentWidth) / 2F;

        if (_badge is not null)
        {
            var badgeBounds = new RectangleF(left, body.Top + (body.Height - badgeSize) / 2F, badgeSize, badgeSize);
            if (Enabled)
            {
                e.Graphics.DrawImage(_badge, badgeBounds);
            }
            else
            {
                ControlPaint.DrawImageDisabled(e.Graphics, _badge, (int)badgeBounds.X, (int)badgeBounds.Y, Color.Transparent);
            }
        }

        using var textBrush = new SolidBrush(Enabled ? ForeColor : Color.FromArgb(120, 130, 140));
        var textTop = body.Top + (body.Height - textSize.Height) / 2F + 1F;
        e.Graphics.DrawString(Text, Font, textBrush, left + badgeSize + gap, textTop);
    }
}

/// <summary>레이더 초록색으로 차오르는 진행 막대.</summary>
internal sealed class ThemedProgressBar : Control
{
    private int _value;

    public ThemedProgressBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
    }

    /// <summary>0~100</summary>
    public int Value
    {
        get => _value;
        set
        {
            _value = Math.Max(0, Math.Min(100, value));
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var outside = Parent?.BackColor ?? UiTheme.Navy;
        e.Graphics.Clear(outside);
        UiTheme.PrepareGraphics(e.Graphics);

        var track = new RectangleF(1F, 3F, Width - 3F, Height - 7F);
        using (var trackPath = UiTheme.RoundedRectangle(track, 4F))
        using (var trackBrush = new SolidBrush(UiTheme.Navy2))
        {
            e.Graphics.FillPath(trackBrush, trackPath);
        }

        if (_value > 0)
        {
            var fill = RectangleF.Inflate(track, -4F, -4F);
            fill.Width = Math.Max(4F, fill.Width * _value / 100F);
            using var fillPath = UiTheme.RoundedRectangle(fill, 2F);
            using var fillBrush = new LinearGradientBrush(fill, UiTheme.Radar, Color.FromArgb(30, 140, 72), LinearGradientMode.Vertical);
            e.Graphics.FillPath(fillBrush, fillPath);
        }

        using var borderPath = UiTheme.RoundedRectangle(track, 4F);
        using var border = new Pen(UiTheme.Steel, 2F);
        e.Graphics.DrawPath(border, borderPath);
    }
}

/// <summary>파일을 끌어다 놓는 점선 영역.</summary>
internal sealed class DropZone : Control
{
    private readonly Font _hintFont;

    public DropZone(string title, string hint)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Text = title;
        Hint = hint;
        Font = UiTheme.TitleFont(13F);
        _hintFont = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    public string Hint { get; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hintFont.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        UiTheme.PrepareGraphics(e.Graphics);

        var zone = new RectangleF(1F, 1F, Width - 3F, Height - 3F);
        using (var path = UiTheme.RoundedRectangle(zone, 4F))
        using (var fill = new SolidBrush(Color.FromArgb(230, UiTheme.Navy2)))
        using (var border = new Pen(UiTheme.Steel, 2F) { DashStyle = DashStyle.Dash })
        {
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(border, path);
        }

        // 레이더 아이콘, 제목, 안내 문구를 한 덩어리로 보고 세로 가운데에 놓는다.
        const float iconSize = 30F;
        const float gap = 8F;
        var titleHeight = e.Graphics.MeasureString(Text, Font).Height;
        var hintHeight = e.Graphics.MeasureString(Hint, _hintFont).Height;
        var top = zone.Top + (zone.Height - iconSize - gap - titleHeight - gap - hintHeight) / 2F;

        UiTheme.DrawRadarIcon(
            e.Graphics,
            new RectangleF(zone.Left + (zone.Width - iconSize) / 2F, top, iconSize, iconSize),
            UiTheme.Radar);

        var titleBounds = new RectangleF(zone.Left + 8F, top + iconSize + gap, zone.Width - 16F, titleHeight);
        var hintBounds = new RectangleF(zone.Left + 8F, titleBounds.Bottom + gap, zone.Width - 16F, hintHeight);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var titleBrush = new SolidBrush(UiTheme.Cyan);
        using var hintBrush = new SolidBrush(UiTheme.SubText);
        e.Graphics.DrawString(Text, Font, titleBrush, titleBounds, format);
        e.Graphics.DrawString(Hint, _hintFont, hintBrush, hintBounds, format);
    }
}

/// <summary>배포 페이지의 .notes: 남색 바탕 + 강철 테두리. 로그 창을 감싼다.</summary>
internal sealed class NotesPanel : Panel
{
    public NotesPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        BackColor = UiTheme.Navy2;
        Padding = new Padding(14, 10, 8, 10);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var outside = Parent?.BackColor ?? UiTheme.Navy;
        e.Graphics.Clear(outside);
        UiTheme.PrepareGraphics(e.Graphics);
        var bounds = new RectangleF(1F, 1F, Width - 3F, Height - 3F);
        using var path = UiTheme.RoundedRectangle(bounds, 4F);
        using var fill = new SolidBrush(BackColor);
        using var border = new Pen(UiTheme.Steel, 2F);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
    }
}

/// <summary>어두운 패널 위에서도 잘 보이도록 직접 그리는 체크박스.</summary>
internal sealed class ThemedCheckBox : CheckBox
{
    public ThemedCheckBox(string text)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Text = text;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        ForeColor = UiTheme.Text;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        AutoSize = false;
        Height = 26;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // 배경은 투명: 부모(격자 패널)가 먼저 그린다.
        InvokePaintBackground(this, e);
        UiTheme.PrepareGraphics(e.Graphics);

        const float boxSize = 16F;
        var box = new RectangleF(1F, (Height - boxSize) / 2F, boxSize, boxSize);
        using (var boxPath = UiTheme.RoundedRectangle(box, 3F))
        {
            using (var fill = new SolidBrush(UiTheme.Navy2))
            {
                e.Graphics.FillPath(fill, boxPath);
            }

            var borderColor = !Enabled ? Color.FromArgb(70, 80, 90) : Focused ? UiTheme.Cyan : UiTheme.Steel;
            using var border = new Pen(borderColor, 1.6F);
            e.Graphics.DrawPath(border, boxPath);
        }

        if (Checked)
        {
            using var checkPen = new Pen(Enabled ? UiTheme.Radar : Color.FromArgb(90, 120, 100), 2.4F)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            e.Graphics.DrawLines(checkPen, new[]
            {
                new PointF(box.Left + 3.5F, box.Top + 8.5F),
                new PointF(box.Left + 6.8F, box.Top + 11.8F),
                new PointF(box.Left + 12.8F, box.Top + 4.5F)
            });
        }

        var textColor = Enabled ? ForeColor : Color.FromArgb(120, 130, 140);
        var textBounds = new RectangleF(box.Right + 8F, 0F, Width - box.Right - 8F, Height);
        using var textBrush = new SolidBrush(textColor);
        using var format = new StringFormat
        {
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        e.Graphics.DrawString(Text, Font, textBrush, textBounds, format);
    }
}
