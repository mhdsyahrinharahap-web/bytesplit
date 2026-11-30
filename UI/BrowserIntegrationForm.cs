using System.Diagnostics;
using System.Drawing.Drawing2D;
using ByteSplit.Core;

namespace ByteSplit.UI;

public sealed class BrowserIntegrationForm : Form
{
    private readonly ThemePalette _palette;
    private readonly TextBox _txtExtId;
    private readonly Label _lblStatus;

    public BrowserIntegrationForm(ThemePalette palette, Icon appIcon)
    {
        _palette = palette;

        Text = "Integrasi Browser (Chrome / Edge / Brave)";
        Icon = appIcon;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = _palette.Surface;
        ForeColor = _palette.Text;

        int y = 18;

        var guideBox = new Panel
        {
            Location = new Point(20, y),
            Size = new Size(480, 96),
            BackColor = _palette.SurfaceSubtle
        };
        guideBox.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, guideBox.Width - 1, guideBox.Height - 1);
            using GraphicsPath path = ThemePalette.CreateRoundedRect(rect, 6);
            using var pen = new Pen(_palette.Border, 1f);
            e.Graphics.DrawPath(pen, path);

            string steps =
                "1. Buka chrome://extensions (atau edge://extensions) dan aktifkan Developer mode.\n" +
                "2. Klik 'Load unpacked' lalu pilih folder 'extension' milik ByteSplit.\n" +
                "3. Salin 32 karakter Extension ID yang muncul, tempel di bawah, lalu klik Daftarkan.";
            TextRenderer.DrawText(
                e.Graphics,
                steps,
                new Font("Segoe UI", 8.8f),
                new Rectangle(12, 10, rect.Width - 24, rect.Height - 20),
                _palette.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.WordBreak);
        };
        Controls.Add(guideBox);

        y += 108;
        var lblId = new Label
        {
            Text = "Extension ID (32 karakter):",
            Location = new Point(20, y),
            AutoSize = true,
            ForeColor = _palette.TextSecondary
        };

        y += 24;
        string savedId = BrowserBridge.GetRegisteredExtensionId();
        _txtExtId = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Text = savedId,
            PlaceholderText = "Contoh: abcdefghijklmnopabcdefghijklmnop",
            Font = Font
        };
        var idInputBox = WrapInput(_txtExtId, 20, y, 388);

        var btnPaste = new FluentButton
        {
            Text = "Tempel",
            Location = new Point(416, y),
            Size = new Size(84, 32),
            Variant = FluentButtonVariant.Secondary
        };
        btnPaste.ApplyPalette(_palette);
        btnPaste.Click += (_, _) =>
        {
            if (Clipboard.ContainsText())
                _txtExtId.Text = Clipboard.GetText().Trim();
        };

        y += 42;
        _lblStatus = new Label
        {
            Location = new Point(20, y),
            Size = new Size(480, 22),
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            AutoEllipsis = true
        };
        UpdateStatusLabel(savedId);

        y += 34;
        var btnOpenExtFolder = new FluentButton
        {
            Text = "Folder Ekstensi",
            Glyph = GlyphKind.Folder,
            Variant = FluentButtonVariant.Ghost,
            Height = 34
        };
        btnOpenExtFolder.ApplyPalette(_palette);
        btnOpenExtFolder.Size = btnOpenExtFolder.GetPreferredSize(Size.Empty);
        btnOpenExtFolder.Location = new Point(20, y);
        btnOpenExtFolder.Click += (_, _) => OpenExtensionFolder();

        var btnRegister = new FluentButton
        {
            Text = "Daftarkan",
            Glyph = GlyphKind.CheckCircle,
            Variant = FluentButtonVariant.Primary,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Height = 34
        };
        btnRegister.ApplyPalette(_palette);
        btnRegister.Size = btnRegister.GetPreferredSize(Size.Empty);
        btnRegister.Location = new Point(500 - btnRegister.Width, y);

        var btnUnregister = new FluentButton
        {
            Text = "Hapus",
            Variant = FluentButtonVariant.DangerGhost,
            Height = 34
        };
        btnUnregister.ApplyPalette(_palette);
        btnUnregister.Size = btnUnregister.GetPreferredSize(Size.Empty);
        btnUnregister.Location = new Point(btnRegister.Left - btnUnregister.Width - 8, y);

        btnRegister.Click += (_, _) =>
        {
            try
            {
                BrowserBridge.RegisterNativeHost(_txtExtId.Text);
                string clean = _txtExtId.Text.Trim().ToLowerInvariant();
                _txtExtId.Text = clean;
                UpdateStatusLabel(clean);
                MessageBox.Show(
                    this,
                    "Integrasi browser berhasil didaftarkan untuk Chrome, Edge, dan Brave.",
                    "Berhasil",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Gagal Mendaftarkan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        btnUnregister.Click += (_, _) =>
        {
            try
            {
                BrowserBridge.UnregisterNativeHost();
                _txtExtId.Text = string.Empty;
                UpdateStatusLabel(string.Empty);
                MessageBox.Show(this, "Integrasi browser telah dihapus.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Gagal Menghapus", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        ClientSize = new Size(520, btnRegister.Bottom + 20);
        Controls.AddRange(new Control[]
        {
            lblId, idInputBox, btnPaste, _lblStatus,
            btnOpenExtFolder, btnUnregister, btnRegister
        });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemePalette.ApplyWindowChrome(Handle, _palette.IsDark);
    }

    private void UpdateStatusLabel(string extId)
    {
        if (!string.IsNullOrEmpty(extId))
        {
            _lblStatus.ForeColor = _palette.Success;
            _lblStatus.Text = $"Status: Terdaftar (ID: {extId})";
        }
        else
        {
            _lblStatus.ForeColor = _palette.TextMuted;
            _lblStatus.Text = "Status: Belum terdaftar";
        }
    }

    private void OpenExtensionFolder()
    {
        string localExt = Path.Combine(AppContext.BaseDirectory, "extension");
        if (Directory.Exists(localExt))
        {
            Process.Start(new ProcessStartInfo(localExt) { UseShellExecute = true });
            return;
        }

        MessageBox.Show(
            this,
            "Folder 'extension' tidak ditemukan di sebelah ByteSplit.exe. Salin folder 'extension' dari repositori GitHub ByteSplit terlebih dahulu.",
            "Folder Ekstensi",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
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