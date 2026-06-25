using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

// წითელი ჩარჩო ჩასაწერი არეალის გარშემო
public class BorderOverlay : Form
{
    public BorderOverlay(Rectangle targetBounds)
    {
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.Manual;
        this.Bounds = targetBounds;
        this.TopMost = true;
        this.ShowInTaskbar = false;
        this.BackColor = Color.Lime;
        this.TransparencyKey = Color.Lime;
        this.DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.RecordRed, 12);
        e.Graphics.DrawRectangle(pen, 0, 0, this.Width, this.Height);
    }
}

// მცურავი premium კონტროლერი (ჩაწერისას)
public class MiniController : Form
{
    private GlassButton btnPause;
    private GlassButton btnStop;
    private AudioMeterBar meterSpeaker;
    private AudioMeterBar meterMic;
    private System.Windows.Forms.Timer audioTimer;
    private System.Windows.Forms.Timer clockTimer;

    private RecorderService _service;
    private Action _onStopCallback;

    private DateTime _startTime = DateTime.Now;
    private TimeSpan _accumulated = TimeSpan.Zero;
    private bool _blinkOn = true;
    private string _timeText = "00:00";

    private float _spkDisplay;
    private float _micDisplay;

    private const int MW = 352;
    private const int MH = 66;
    private const int MRadius = 20;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x00020000; return cp; } // CS_DROPSHADOW
    }

    public MiniController(RecorderService service, Rectangle targetBounds, Action onStopCallback)
    {
        _service = service;
        _onStopCallback = onStopCallback;

        this.FormBorderStyle = FormBorderStyle.None;
        this.ClientSize = new Size(MW, MH);
        this.TopMost = true;
        this.ShowInTaskbar = false;
        this.BackColor = Color.FromArgb(24, 24, 27);
        this.DoubleBuffered = true;
        this.StartPosition = FormStartPosition.Manual;

        int centerX = targetBounds.X + (targetBounds.Width - MW) / 2;
        int centerY = targetBounds.Y + 15;
        this.Location = new Point(centerX, centerY);

        this.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Native.Drag(Handle); };

        meterSpeaker = new AudioMeterBar { Location = new Point(100, 22), Size = new Size(120, 6) };
        meterMic = new AudioMeterBar { Location = new Point(100, 38), Size = new Size(120, 6) };

        btnPause = new GlassButton { Icon = "pause", Caption = "", CornerRadius = 14, Location = new Point(240, 13), Size = new Size(44, 40) };
        btnPause.Click += BtnPause_Click;

        btnStop = new GlassButton { Icon = "stop", Caption = "", CornerRadius = 14, Accent = Theme.DangerRed, Location = new Point(290, 13), Size = new Size(44, 40) };
        btnStop.Click += BtnStop_Click;

        this.Controls.AddRange(new Control[] { meterSpeaker, meterMic, btnPause, btnStop });

        audioTimer = new System.Windows.Forms.Timer { Interval = 60 };
        audioTimer.Tick += (s, e) =>
        {
            float spk = AudioMeter.GetSpeakerPeak();
            float mic = AudioMeter.GetMicPeak();
            _spkDisplay = spk > _spkDisplay ? spk : _spkDisplay * 0.78f + spk * 0.22f;
            _micDisplay = mic > _micDisplay ? mic : _micDisplay * 0.78f + mic * 0.22f;
            meterSpeaker.Level = _spkDisplay;
            meterMic.Level = _micDisplay;
        };
        audioTimer.Start();

        clockTimer = new System.Windows.Forms.Timer { Interval = 500 };
        clockTimer.Tick += (s, e) =>
        {
            if (!_service.IsPaused)
            {
                var total = _accumulated + (DateTime.Now - _startTime);
                _timeText = $"{(int)total.TotalMinutes:00}:{total.Seconds:00}";
            }
            _blinkOn = _service.IsPaused ? true : !_blinkOn;
            Invalidate(new Rectangle(0, 0, 100, MH));
        };
        clockTimer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        using var p = Draw.RoundedPath(new Rectangle(0, 0, Width, Height), MRadius);
        this.Region = new Region(p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width, Height);
        using (var bg = new LinearGradientBrush(rect, Color.FromArgb(40, 40, 45), Color.FromArgb(24, 24, 27), LinearGradientMode.Vertical))
            g.FillRectangle(bg, rect);
        using (var path = Draw.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), MRadius))
        using (var pen = new Pen(Theme.Hairline, 1f))
            g.DrawPath(pen, path);

        // ჩაწერის წითელი წერტილი (ციმციმებს)
        if (_blinkOn)
        {
            using var dot = new SolidBrush(Theme.RecordRed);
            g.FillEllipse(dot, 18, MH / 2 - 5, 10, 10);
        }

        // დრო
        TextRenderer.DrawText(g, _timeText, Fonts.Get(13f, FontStyle.Bold),
            new Rectangle(34, 0, 60, MH), Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }

    private void BtnPause_Click(object? sender, EventArgs e)
    {
        if (_service.IsPaused)
        {
            _service.Resume();
            _startTime = DateTime.Now;
            btnPause.Icon = "pause";
            btnPause.Invalidate();
        }
        else
        {
            _service.Pause();
            _accumulated += DateTime.Now - _startTime;
            btnPause.Icon = "start";
            btnPause.Invalidate();
        }
    }

    private void BtnStop_Click(object? sender, EventArgs e)
    {
        audioTimer.Stop();
        clockTimer.Stop();
        _service.Stop();
        _onStopCallback();
        this.Close();
    }
}

// სქრინშოტის ამოჭრის ფანჯარა
public class SnippingForm : Form
{
    private Point _startPos;
    private Rectangle _currentRect;
    private Rectangle _oldRect;
    private bool _isDrawing = false;
    private Bitmap _screenShot;
    private string _savePath;
    private Action _onCloseCallback;

    public SnippingForm(Bitmap screenShot, string savePath, Action onCloseCallback)
    {
        _screenShot = screenShot;
        _savePath = savePath;
        _onCloseCallback = onCloseCallback;

        this.FormBorderStyle = FormBorderStyle.None;
        this.Bounds = SystemInformation.VirtualScreen;
        this.StartPosition = FormStartPosition.Manual;
        this.DoubleBuffered = true;
        this.Cursor = Cursors.Cross;
        this.TopMost = true;

        this.BackgroundImage = _screenShot;
        this.BackgroundImageLayout = ImageLayout.None;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var dimBrush = new SolidBrush(Color.FromArgb(110, Color.Black));

        if (_isDrawing && _currentRect.Width > 0 && _currentRect.Height > 0)
        {
            e.Graphics.FillRectangle(dimBrush, 0, 0, _currentRect.X, this.Height);
            e.Graphics.FillRectangle(dimBrush, _currentRect.Right, 0, this.Width - _currentRect.Right, this.Height);
            e.Graphics.FillRectangle(dimBrush, _currentRect.X, 0, _currentRect.Width, _currentRect.Y);
            e.Graphics.FillRectangle(dimBrush, _currentRect.X, _currentRect.Bottom, _currentRect.Width, this.Height - _currentRect.Bottom);

            using var pen = new Pen(Theme.RecordRed, 2);
            e.Graphics.DrawRectangle(pen, _currentRect);
        }
        else if (!_isDrawing)
        {
            e.Graphics.FillRectangle(dimBrush, this.ClientRectangle);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _isDrawing = true;
            _startPos = e.Location;
            _currentRect = new Rectangle(_startPos, new Size(0, 0));
            _oldRect = _currentRect;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_isDrawing)
        {
            _oldRect = _currentRect;
            int x = Math.Min(_startPos.X, e.X);
            int y = Math.Min(_startPos.Y, e.Y);
            int width = Math.Abs(_startPos.X - e.X);
            int height = Math.Abs(_startPos.Y - e.Y);
            _currentRect = new Rectangle(x, y, width, height);

            Rectangle combined = Rectangle.Union(_oldRect, _currentRect);
            combined.Inflate(10, 10);
            this.Invalidate(combined);
            this.Update();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _isDrawing)
        {
            _isDrawing = false;
            if (_currentRect.Width > 5 && _currentRect.Height > 5)
            {
                this.Hide();
                SaveCrop();
            }
            _onCloseCallback();
            this.Close();
        }
    }

    private void SaveCrop()
    {
        try
        {
            using Bitmap cropped = new Bitmap(_currentRect.Width, _currentRect.Height);
            using (Graphics g = Graphics.FromImage(cropped))
                g.DrawImage(_screenShot, new Rectangle(0, 0, cropped.Width, cropped.Height), _currentRect, GraphicsUnit.Pixel);

            string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            string fullPath = Path.Combine(_savePath, fileName);
            cropped.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
            MessageBox.Show($"სქრინშოტი შეინახა:\n{fullPath}", "წარმატება", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"შეცდომა: {ex.Message}");
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            _onCloseCallback();
            this.Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}