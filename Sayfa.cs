using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

partial class Sayfa : Form, IMessageFilter {
    readonly FlowLayoutPanel bar = new FlowLayoutPanel();
    readonly Panel desk = new Panel();
    readonly PictureBox sheet = new PictureBox();
    readonly Label counter = new Label();
    Button prev, next, zoomOut, zoomIn, fit, rotate;
    PdfDocument document;
    int number, angle, version, openVersion;
    double scale = 1;
    bool fitting = true;
    readonly Label welcome = new Label();
    readonly Timer resizeTimer = new Timer();
    readonly Label status = new Label();

    public Sayfa(string path) {
        Text = "Sayfa  •  PDF Okuyucu";
        Size = new Size(1040, 780);
        MinimumSize = new Size(700, 400);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        AllowDrop = true;
        KeyPreview = true;
        desk.Dock = DockStyle.Fill;
        desk.BackColor = Color.FromArgb(230, 237, 244);
        desk.AutoScroll = true;
        sheet.SizeMode = PictureBoxSizeMode.Normal;
        sheet.Visible = false;
        desk.Controls.Add(sheet);
        welcome.Text = "Bir PDF aç\n\nDosyanı buraya sürükle veya PDF aç düğmesini kullan.";
        welcome.TextAlign = ContentAlignment.MiddleCenter;
        welcome.ForeColor = Color.FromArgb(82, 72, 65);
        welcome.Dock = DockStyle.Fill;
        desk.Controls.Add(welcome);
        Controls.Add(desk);
        bar.Dock = DockStyle.Top;
        bar.AutoSize = true;
        bar.WrapContents = true;
        bar.Padding = new Padding(8);
        bar.BackColor = Color.FromArgb(238, 235, 253);
        Controls.Add(bar);
        Button open = Add("PDF aç", delegate { Pick(); });
        open.BackColor = Color.FromArgb(99, 65, 184);
        open.ForeColor = Color.White;
        prev = Add("‹ Geri", delegate { MovePage(-1); });
        counter.AutoSize = false;
        counter.Size = new Size(85, 32);
        counter.TextAlign = ContentAlignment.MiddleCenter;
        bar.Controls.Add(counter);
        next = Add("İleri ›", delegate { MovePage(1); });
        zoomOut = Add("−", delegate { Zoom(0.8); });
        zoomIn = Add("+", delegate { Zoom(1.25); });
        fit = Add("Sayfaya sığdır", delegate { fitting = true; Render(); });
        rotate = Add("Döndür", delegate { angle = (angle + 1) % 4; Render(); });
        SetupTools();
        status.Dock = DockStyle.Bottom;
        status.Height = 28;
        status.Padding = new Padding(12, 3, 0, 0);
        Controls.Add(status);
        RefreshControls();
        resizeTimer.Interval = 160;
        resizeTimer.Tick += delegate { resizeTimer.Stop(); if (document != null) Render(); };
        desk.Resize += delegate { resizeTimer.Stop(); resizeTimer.Start(); };
        DragEnter += delegate(object sender, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += delegate(object sender, DragEventArgs e) { string[] files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files != null && files.Length > 0) Open(files[0]); };
        KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.Control && e.KeyCode == Keys.O) Pick();
            else if (e.KeyCode == Keys.Left) MovePage(-1);
            else if (e.KeyCode == Keys.Right) MovePage(1);
        };
        Shown += delegate { if (path != null) Open(path); };
    }
    Button Add(string text, EventHandler action) {
        Button b = new SoftButton { Text = text, AutoSize = true, MinimumSize = new Size(35, 32), Width = 36, FlatStyle = FlatStyle.Flat };
        b.FlatAppearance.BorderSize = 0;
        b.Click += action;
        bar.Controls.Add(b);
        return b;
    }
    void Pick() {
        using (OpenFileDialog picker = new OpenFileDialog { Filter = "PDF belgeleri (*.pdf)|*.pdf", Title = "PDF aç" })
            if (picker.ShowDialog(this) == DialogResult.OK) Open(picker.FileName);
    }
    async void Open(string path) {
        int request = ++openVersion;
        try {
            StorageFile file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
            PdfDocument loaded = await PdfDocument.LoadFromFileAsync(file);
            if (request != openVersion || IsDisposed) return;
            var notes = await Task.Run(() => ReadMarks(path));
            if (request != openVersion || IsDisposed) return;
            sourcePath = Path.GetFullPath(path); marks = notes; document = loaded;
            number = angle = 0;
            fitting = true;
            Text = Path.GetFileName(path) + "  •  Sayfa";
            welcome.Hide();
            Render();
        } catch (Exception) {
            if (request == openVersion && !IsDisposed) MessageBox.Show(this, "PDF açılamadı. Dosya şifreli veya hasarlı olabilir.", "Sayfa");
        }
    }
    void MovePage(int delta) {
        if (document == null || number + delta < 0 || number + delta >= document.PageCount) return;
        number += delta;
        Render();
    }
    void Zoom(double factor) {
        fitting = false;
        scale = Math.Max(.1, Math.Min(4, scale * factor));
        Render();
    }
    void RefreshControls() {
        bool ready = document != null;
        prev.Enabled = ready && number > 0;
        next.Enabled = ready && number + 1 < document.PageCount;
        zoomIn.Enabled = zoomOut.Enabled = rotate.Enabled = fit.Enabled = ready;
        UpdateTools(ready);
        counter.Text = ready ? (number + 1) + " / " + document.PageCount : "—";
        status.Text = ready ? "Yakınlaştırma  %" + Math.Round(scale * 100) : "Dosya açmak için Ctrl + O";
    }
    async void Render() {
        int request = ++version; displayed = -1; stroke = null;
        try {
            using (PdfPage page = document.GetPage((uint)number))
            using (InMemoryRandomAccessStream buffer = new InMemoryRandomAccessStream()) {
                double w = page.Size.Width, h = page.Size.Height;
                if (fitting) scale = Math.Max(.01, Math.Min((desk.ClientSize.Width - 32) / (angle % 2 == 0 ? w : h), (desk.ClientSize.Height - 32) / (angle % 2 == 0 ? h : w)));
                scale = Math.Min(scale, 5000 / Math.Max(w, h));
                RefreshControls();
                await page.RenderToStreamAsync(buffer, new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(w * scale)) });
                if (request != version || IsDisposed) return;
                buffer.Seek(0);
                using (Stream stream = buffer.AsStreamForRead())
                using (Image image = Image.FromStream(stream)) {
                    Bitmap result = new Bitmap(image);
                    result.RotateFlip((RotateFlipType)angle);
                    desk.AutoScrollPosition = Point.Empty;
                    Image old = sheet.Image;
                    sheet.Image = result;
                    sheet.Size = result.Size;
                    sheet.Location = new Point(Math.Max(12, (desk.ClientSize.Width - result.Width) / 2), 12);
                    displayed = number; sheet.Show(); sheet.Invalidate();
                    if (old != null) old.Dispose();
                }
            }
        } catch (Exception) {
            if (request == version && !IsDisposed) { sheet.Hide(); status.Text = "Sayfa görüntülenemedi."; }
        }
    }
    [STAThread] static void Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += ResolveLibrary;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Sayfa(args.Length > 0 ? args[0] : null));
    }
}
