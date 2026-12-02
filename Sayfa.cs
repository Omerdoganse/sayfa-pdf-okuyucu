using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

class PdfSource {
    public string Path;
    public PdfDocument Doc;
}

partial class Sayfa : Form, IMessageFilter {
    readonly FlowLayoutPanel bar = new FlowLayoutPanel();
    readonly FlowLayoutPanel editBar = new FlowLayoutPanel();
    readonly Panel desk = new Panel();
    readonly PictureBox sheet = new PictureBox();
    readonly Label counter = new Label();
    Button prev, next, zoomOut, zoomIn, fit, rotate, defaultButton;
    List<PdfSource> sources = new List<PdfSource>();
    List<PageRef> pages = new List<PageRef>();
    int number, angle, version, openVersion;
    double scale = 1, pagePoints = 792;
    bool fitting = true, dirty;
    readonly Label welcome = new Label();
    readonly Timer resizeTimer = new Timer();
    readonly Label status = new Label();

    bool Ready { get { return pages.Count > 0; } }
    PageRef Cur { get { return pages[number]; } }
    int Rot { get { return (angle + Cur.Turn) % 4; } }

    public Sayfa(string path) {
        Text = "Sayfa  •  PDF Okuyucu";
        Icon = AppIcon();
        Size = new Size(1100, 800);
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
        editBar.Dock = DockStyle.Top;
        editBar.AutoSize = true;
        editBar.WrapContents = true;
        editBar.Padding = new Padding(8, 4, 8, 6);
        editBar.BackColor = Color.FromArgb(248, 246, 255);
        editBar.Visible = false;
        Controls.Add(editBar);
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
        defaultButton = Add("Varsayılan yap", delegate { Integration.MakeDefault(this); RefreshDefault(); });
        status.Dock = DockStyle.Bottom;
        status.Height = 28;
        status.Padding = new Padding(12, 3, 0, 0);
        Controls.Add(status);
        RefreshControls();
        resizeTimer.Interval = 160;
        resizeTimer.Tick += delegate { resizeTimer.Stop(); if (Ready) Render(); };
        desk.Resize += delegate { resizeTimer.Stop(); resizeTimer.Start(); };
        DragEnter += delegate(object sender, DragEventArgs e) { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += delegate(object sender, DragEventArgs e) { string[] files = e.Data.GetData(DataFormats.FileDrop) as string[]; if (files != null && files.Length > 0) Open(files[0]); };
        KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.Control && e.KeyCode == Keys.O) Pick();
            else if (e.Control && e.KeyCode == Keys.S) { if (Ready) SaveEdited(true); }
            else if (e.Control && e.KeyCode == Keys.Z) Undo();
            else if (e.KeyCode == Keys.Escape) SetTool(Tool.None);
            else if (e.KeyCode == Keys.Left) MovePage(-1);
            else if (e.KeyCode == Keys.Right) MovePage(1);
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!ConfirmDiscard()) e.Cancel = true; };
        Activated += delegate { RefreshDefault(); };
        Shown += delegate {
            Integration.Register();
            Integration.EnsureShortcut();
            RefreshDefault();
            if (path != null) Open(path);
            else Integration.OfferDefault(this);
            RefreshDefault();
        };
    }
    static Icon AppIcon() {
        try {
            using (Stream s = typeof(Sayfa).Assembly.GetManifestResourceStream("Sayfa.ico"))
                return s == null ? null : new Icon(s);
        } catch (Exception) { return null; }
    }
    void RefreshDefault() {
        if (defaultButton != null) defaultButton.Visible = !Integration.IsDefault();
    }
    Button Add(string text, EventHandler action) { return Add(bar, text, action); }
    Button Add(FlowLayoutPanel panel, string text, EventHandler action) {
        Button b = new SoftButton { Text = text, AutoSize = true, MinimumSize = new Size(35, 32), Width = 36, FlatStyle = FlatStyle.Flat };
        b.FlatAppearance.BorderSize = 0;
        b.Click += action;
        panel.Controls.Add(b);
        return b;
    }
    void Pick() {
        using (OpenFileDialog picker = new OpenFileDialog { Filter = "PDF belgeleri (*.pdf)|*.pdf", Title = "PDF aç" })
            if (picker.ShowDialog(this) == DialogResult.OK) Open(picker.FileName);
    }
    static async Task<PdfDocument> LoadPdf(string fullPath) {
        StorageFile file = await WinRt.Await(StorageFile.GetFileFromPathAsync(fullPath));
        return await WinRt.Await(PdfDocument.LoadFromFileAsync(file));
    }
    async void Open(string path) {
        if (!ConfirmDiscard()) return;
        int request = ++openVersion;
        try {
            string full = Path.GetFullPath(path);
            PdfDocument loaded = await LoadPdf(full);
            if (request != openVersion || IsDisposed) return;
            var notes = await Task.Run(() => ReadMarks(full));
            if (request != openVersion || IsDisposed) return;
            sourcePath = full; marks = notes;
            sources = new List<PdfSource> { new PdfSource { Path = full, Doc = loaded } };
            pages = new List<PageRef>();
            for (int i = 0; i < loaded.PageCount; i++) pages.Add(new PageRef { Src = 0, Index = i });
            history.Clear();
            dirty = false;
            number = angle = 0;
            fitting = true;
            UpdateTitle();
            welcome.Hide();
            Render();
        } catch (Exception) {
            if (request == openVersion && !IsDisposed) MessageBox.Show(this, "PDF açılamadı. Dosya şifreli veya hasarlı olabilir.", "Sayfa");
        }
    }
    void UpdateTitle() {
        Text = (dirty ? "● " : "") + Path.GetFileName(sourcePath) + "  •  Sayfa";
    }
    void MovePage(int delta) {
        if (!Ready || number + delta < 0 || number + delta >= pages.Count) return;
        number += delta;
        Render();
    }
    void Zoom(double factor) {
        if (!Ready) return;
        fitting = false;
        scale = Math.Max(.1, Math.Min(4, scale * factor));
        Render();
    }
    void RefreshControls() {
        bool ready = Ready;
        prev.Enabled = ready && number > 0;
        next.Enabled = ready && number + 1 < pages.Count;
        zoomIn.Enabled = zoomOut.Enabled = rotate.Enabled = fit.Enabled = ready;
        UpdateTools(ready);
        counter.Text = ready ? (number + 1) + " / " + pages.Count : "—";
        status.Text = ready ? "Yakınlaştırma  %" + Math.Round(scale * 100) : "Dosya açmak için Ctrl + O";
    }
    async void Render() {
        if (!Ready) return;
        int request = ++version; displayed = -1; stroke = null; dragStart = null; moving = null; pressing = false;
        try {
            PageRef current = Cur;
            int turn = Rot;
            using (PdfPage page = sources[current.Src].Doc.GetPage((uint)current.Index))
            using (InMemoryRandomAccessStream buffer = new InMemoryRandomAccessStream()) {
                double w = page.Size.Width, h = page.Size.Height;
                pagePoints = h * 0.75;
                if (fitting) scale = Math.Max(.01, Math.Min((desk.ClientSize.Width - 32) / (turn % 2 == 0 ? w : h), (desk.ClientSize.Height - 32) / (turn % 2 == 0 ? h : w)));
                scale = Math.Min(scale, 5000 / Math.Max(w, h));
                RefreshControls();
                await WinRt.Await(page.RenderToStreamAsync(buffer, new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(w * scale)) }));
                if (request != version || IsDisposed) return;
                byte[] data = await WinRt.ReadAll(buffer);
                if (request != version || IsDisposed) return;
                using (Stream stream = new MemoryStream(data))
                using (Image image = Image.FromStream(stream)) {
                    Bitmap result = new Bitmap(image);
                    result.RotateFlip((RotateFlipType)turn);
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
