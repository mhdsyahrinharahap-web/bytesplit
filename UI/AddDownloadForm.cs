using System.Drawing.Drawing2D;
using ByteSplit.Core;

namespace ByteSplit.UI;

public sealed class AddDownloadForm : Form
{
    private readonly ThemePalette _palette;
    private readonly TextBox _txtUrl;
    private readonly TextBox _txtCustomName;
    private readonly TextBox _txtFolder;
    private readonly FluentComboBox _cmbConnections;
    private readonly FluentCheckBox _chkAutoCategorize;
    private readonly Panel _infoCard;
    private readonly Label _lblFileInfoTitle;
    private readonly Label _lblFileInfoMeta;
    private CancellationTokenSource? _probeCts;
    private string _detectedCategory = "Other";
    private bool _probeHasError;

    public string ResultUrl => _txtUrl.Text.Trim();
    public string ResultCustomName => _txtCustomName.Text.Trim();
    public string ResultFolder => _txtFolder.Text.Trim();
    public int ResultConnections => int.TryParse(_cmbConnections.SelectedItem?.Split(' ')[0], out int c) ? c : 8;
    public bool ResultAutoCategorize => _chkAutoCategorize.Checked;
    public bool ResultStartImmediately { get; private set; } = true;
    public string? ResultReferrer { get; }
    public string? ResultUserAgent { get; }
    public string? ResultCookie { get; }

    public AddDownloadForm(
        string defaultFolder,
        string? prefillUrl,
        bool fromClipboard,
        ThemePalette palette,
        Icon appIcon,
        BrowserDownloadRequest? browserRequest = null,
        bool standalonePopup = false)
    {
        _palette = palette;
        ResultReferrer = browserRequest?.Referrer;
        ResultUserAgent = browserRequest?.UserAgent;
        ResultCookie = browserRequest?.Cookie;

        bool fromBrowser = browserRequest != null;
        string initialUrl = browserRequest?.Url ?? prefillUrl ?? string.Empty;
        string initialName = browserRequest?.FileName ?? string.Empty;
        _detectedCategory = CategoryHelper.DetectCategory(!string.IsNullOrWhiteSpace(initialName) ? initialName : initialUrl);

        Text = fromBrowser ? "Unduhan Baru dari Browser — ByteSplit" : "Tambah Unduhan Baru";
        Icon = appIcon;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = standalonePopup;
        TopMost = standalonePopup;
        StartPosition = standalonePopup ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = _palette.Surface;
        ForeColor = _palette.Text;

        int y = 16;

        // Kartu Info File Ala IDM (Ikon Kategori + Ukuran File + Status Sesi)
        _infoCard = new Panel
        {
            Location = new Point(20, y),
            Size = new Size(496, 54),
            BackColor = _palette.SurfaceSubtle
        };
        _infoCard.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, _infoCard.Width - 1, _infoCard.Height - 1);
            using GraphicsPath path = ThemePalette.CreateRoundedRect(rect, 8);
            using var pen = new Pen(_probeHasError ? _palette.Danger : _palette.BorderStrong, 1f);
            e.Graphics.DrawPath(pen, path);

            var iconBg = new Rectangle(12, 11, 32, 32);
            using var iconBgPath = ThemePalette.CreateRoundedRect(iconBg, 6);
            using var iconBgBrush = new SolidBrush(_probeHasError ? _palette.DangerSoft : _palette.PrimarySoft);
            e.Graphics.FillPath(iconBgBrush, iconBgPath);

            var glyphRect = new Rectangle(20, 19, 16, 16);
            FluentGlyphs.Draw(
                e.Graphics,
                FluentGlyphs.ForCategory(_detectedCategory),
                glyphRect,
                _probeHasError ? _palette.Danger : _palette.Primary,
                1.6f);
        };

        string initialSourceLabel = fromBrowser
            ? "Ditangkap dari Browser (Cookie & Referer aktif)"
            : (fromClipboard ? "Tautan terdeteksi dari Clipboard" : "Informasi Berkas");

        _lblFileInfoTitle = new Label
        {
            Text = initialSourceLabel,
            Location = new Point(54, 8),
            Size = new Size(430, 20),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = _palette.Text,
            AutoEllipsis = true
        };

        string initialSizeText = browserRequest is { FileSize: > 0 }
            ? $"Perkiraan ukuran: {FormatBytes(browserRequest.FileSize)}  •  Memeriksa server..."
            : (string.IsNullOrWhiteSpace(initialUrl) ? "Masukkan atau tempel URL unduhan di bawah" : "Memeriksa informasi ukuran & dukungan resume...");

        _lblFileInfoMeta = new Label
        {
            Text = initialSizeText,
            Location = new Point(54, 28),
            Size = new Size(430, 18),
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = _palette.TextSecondary,
            AutoEllipsis = true
        };

        _infoCard.Controls.Add(_lblFileInfoTitle);
        _infoCard.Controls.Add(_lblFileInfoMeta);
        Controls.Add(_infoCard);

        y += 66;
        var lblUrl = new Label { Text = "URL Unduhan (HTTP / HTTPS):", Location = new Point(20, y), AutoSize = true, ForeColor = _palette.TextSecondary };
        y += 22;
        _txtUrl = new TextBox { BorderStyle = BorderStyle.None, Text = initialUrl, Font = Font };
        var urlBox = WrapInput(_txtUrl, 20, y, 404);
        var btnPaste = new FluentButton { Text = "Tempel", Location = new Point(432, y), Size = new Size(84, 32), Variant = FluentButtonVariant.Secondary };
        btnPaste.ApplyPalette(_palette);
        btnPaste.Click += (_, _) =>
        {
            if (Clipboard.ContainsText())
            {
                _txtUrl.Text = Clipboard.GetText().Trim();
                StartLiveProbe();
            }
        };

        y += 42;
        var lblCustom = new Label { Text = "Simpan Sebagai (Opsional):", Location = new Point(20, y), AutoSize = true, ForeColor = _palette.TextSecondary };
        y += 22;
        _txtCustomName = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Text = initialName,
            PlaceholderText = "Otomatis menggunakan nama file dari server",
            Font = Font
        };
        var customBox = WrapInput(_txtCustomName, 20, y, 496);

        y += 42;
        var lblFolder = new Label { Text = "Folder Penyimpanan:", Location = new Point(20, y), AutoSize = true, ForeColor = _palette.TextSecondary };
        y += 22;
        _txtFolder = new TextBox { BorderStyle = BorderStyle.None, Text = defaultFolder, Font = Font };
        var folderBox = WrapInput(_txtFolder, 20, y, 404);
        var btnBrowse = new FluentButton { Text = "Pilih...", Glyph = GlyphKind.Folder, Location = new Point(432, y), Size = new Size(84, 32), Variant = FluentButtonVariant.Secondary };
        btnBrowse.ApplyPalette(_palette);
        btnBrowse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = _txtFolder.Text };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _txtFolder.Text = dlg.SelectedPath;
        };

        y += 42;
        var lblConn = new Label { Text = "Koneksi:", Location = new Point(20, y), AutoSize = true, ForeColor = _palette.TextSecondary };
        y += 22;
        _cmbConnections = new FluentComboBox { Location = new Point(20, y), Size = new Size(156, 32) };
        _cmbConnections.SetItems(new[] { "1 Koneksi", "2 Koneksi", "4 Koneksi", "8 Koneksi", "12 Koneksi", "16 Koneksi" });
        _cmbConnections.SelectedIndex = 3;
        _cmbConnections.ApplyPalette(_palette);

        _chkAutoCategorize = new FluentCheckBox
        {
            Text = "Kelompokkan ke folder kategori",
            Location = new Point(192, y),
            Checked = true
        };
        _chkAutoCategorize.ApplyPalette(_palette);

        y += 48;
        var btnStart = new FluentButton
        {
            Text = "Mulai Unduh",
            Glyph = GlyphKind.Downloading,
            Variant = FluentButtonVariant.Primary,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Height = 34
        };
        btnStart.ApplyPalette(_palette);
        btnStart.Size = btnStart.GetPreferredSize(Size.Empty);
        btnStart.Location = new Point(516 - btnStart.Width, y);

        var btnLater = new FluentButton
        {
            Text = "Unduh Nanti",
            Glyph = GlyphKind.Pause,
            Variant = FluentButtonVariant.Secondary,
            Height = 34
        };
        btnLater.ApplyPalette(_palette);
        btnLater.Size = btnLater.GetPreferredSize(Size.Empty);
        btnLater.Location = new Point(btnStart.Left - btnLater.Width - 8, y);

        var btnCancel = new FluentButton
        {
            Text = "Batal",
            Variant = FluentButtonVariant.Ghost,
            DialogResult = DialogResult.Cancel,
            Height = 34
        };
        btnCancel.ApplyPalette(_palette);
        btnCancel.Size = btnCancel.GetPreferredSize(Size.Empty);
        btnCancel.Location = new Point(btnLater.Left - btnCancel.Width - 8, y);

        void ConfirmAndClose(bool startNow)
        {
            if (string.IsNullOrWhiteSpace(_txtUrl.Text))
            {
                _probeHasError = true;
                _lblFileInfoTitle.ForeColor = _palette.Danger;
                _lblFileInfoTitle.Text = "URL unduhan wajib diisi";
                _infoCard.Invalidate();
                _txtUrl.Focus();
                return;
            }
            ResultStartImmediately = startNow;
            DialogResult = DialogResult.OK;
            Close();
        }

        btnStart.Click += (_, _) => ConfirmAndClose(true);
        btnLater.Click += (_, _) => ConfirmAndClose(false);

        ClientSize = new Size(536, btnStart.Bottom + 18);

        Controls.AddRange(new Control[]
        {
            lblUrl, urlBox, btnPaste,
            lblCustom, customBox,
            lblFolder, folderBox, btnBrowse,
            lblConn, _cmbConnections, _chkAutoCategorize,
            btnCancel, btnLater, btnStart
        });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemePalette.ApplyWindowChrome(Handle, _palette.IsDark);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        if (!string.IsNullOrWhiteSpace(_txtUrl.Text))
        {
            StartLiveProbe();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _probeCts?.Cancel();
        _probeCts?.Dispose();
        _probeCts = null;
        base.OnFormClosed(e);
    }

    private void StartLiveProbe()
    {
        string rawUrl = _txtUrl.Text.Trim();
        if (string.IsNullOrWhiteSpace(rawUrl)) return;

        _probeCts?.Cancel();
        _probeCts?.Dispose();
        _probeCts = new CancellationTokenSource();
        CancellationToken ct = _probeCts.Token;

        _probeHasError = false;
        _lblFileInfoTitle.ForeColor = _palette.Text;
        _lblFileInfoMeta.ForeColor = _palette.TextSecondary;
        _lblFileInfoMeta.Text = "Menghubungi server untuk cek ukuran file...";
        _infoCard.Invalidate();

        _ = Task.Run(async () =>
        {
            try
            {
                ProbeResult meta = await HttpProber.ProbeAsync(rawUrl, ct, ResultReferrer, ResultUserAgent, ResultCookie);
                if (ct.IsCancellationRequested || IsDisposed) return;

                BeginInvoke(() =>
                {
                    if (IsDisposed) return;
                    _probeHasError = false;
                    if (string.IsNullOrWhiteSpace(_txtCustomName.Text))
                    {
                        _txtCustomName.Text = meta.FileName;
                    }

                    string nameForCat = !string.IsNullOrWhiteSpace(_txtCustomName.Text) ? _txtCustomName.Text : meta.FileName;
                    _detectedCategory = CategoryHelper.DetectCategory(nameForCat);

                    string sizePart = meta.TotalSize > 0 ? FormatBytes(meta.TotalSize) : "Ukuran tidak diketahui";
                    string rangePart = meta.SupportsRange ? "Resume didukung (Multi-segmen)" : "Unduhan tunggal (Non-resume)";

                    _lblFileInfoTitle.ForeColor = _palette.Text;
                    _lblFileInfoTitle.Text = $"{nameForCat}  ({_detectedCategory})";
                    _lblFileInfoMeta.ForeColor = _palette.Success;
                    _lblFileInfoMeta.Text = $"{sizePart}  •  {rangePart}";
                    _infoCard.Invalidate();
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested || IsDisposed) return;
                BeginInvoke(() =>
                {
                    if (IsDisposed) return;
                    _probeHasError = true;
                    _lblFileInfoTitle.ForeColor = _palette.Danger;
                    _lblFileInfoTitle.Text = "Info server tidak dapat diperiksa otomatis";
                    _lblFileInfoMeta.ForeColor = _palette.TextSecondary;
                    _lblFileInfoMeta.Text = ex.Message;
                    _infoCard.Invalidate();
                });
            }
        }, ct);
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int idx = 0;
        double val = bytes;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return $"{val.ToString(idx == 0 ? "F0" : "F2")} {units[idx]}";
    }

    private Panel WrapInput(TextBox txt, int x, int y, int width)
    {
        var box = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(width, 32),
            BackColor = _palette.SurfaceSubtle
        };
        txt.BackColor = _palette.SurfaceSubtle;
        txt.ForeColor = _palette.Text;
        txt.Location = new Point(10, 7);
        txt.Width = width - 20;
        box.Controls.Add(txt);
        box.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, box.Width - 1, box.Height - 1);
            using GraphicsPath path = ThemePalette.CreateRoundedRect(rect, 6);
            using var pen = new Pen(txt.Focused ? _palette.Primary : _palette.BorderStrong, 1f);
            e.Graphics.DrawPath(pen, path);
        };
        txt.GotFocus += (_, _) => box.Invalidate();
        txt.LostFocus += (_, _) => box.Invalidate();
        return box;
    }
}