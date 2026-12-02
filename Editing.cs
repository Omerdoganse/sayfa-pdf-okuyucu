using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;

// Sayfaya eklenen bir öğe. Koordinatlar sayfa alanında 0..1 aralığındadır.
public class EditItem {
    public const int Text = 0, Highlight = 1, Cover = 2;
    public const float LineGap = 1.15f;
    public int Kind;
    public float X, Y, W, H;
    public float Size;                 // yazı yüksekliği / sayfa yüksekliği
    public int Color = -16777216;      // ARGB, varsayılan siyah
    public int Style;                  // 1 kalın, 2 italik, 4 altı çizili
    public string Font = "Arial";
    [System.Xml.Serialization.XmlElement("Text")] public string Body;
    public static string[] Lines(string text) { return (text ?? "").Replace("\r", "").Split('\n'); }
}

// Belgedeki bir sayfanın yeri: hangi PDF'den, kaçıncı sayfa, ek döndürme ve işaretleri.
public class PageRef {
    public int Src, Index, Turn;
    public PageMark Mark;
}

public class TextStyle {
    public string Text = "";
    public string Font = "Arial";
    public float Points = 14;
    public int Style;
    public int Color = -16777216;
    public bool Delete;

    public TextStyle Copy() { return (TextStyle)MemberwiseClone(); }
    public void ApplyTo(EditItem item, double pagePoints) {
        item.Body = Text; item.Font = Font; item.Style = Style; item.Color = Color;
        item.Size = (float)(Points / Math.Max(1, pagePoints));
    }
    public static TextStyle From(EditItem item, double pagePoints) {
        return new TextStyle { Text = item.Body, Font = item.Font ?? "Arial", Style = item.Style, Color = item.Color,
            Points = (float)Math.Max(4, Math.Round(item.Size * pagePoints * 2) / 2) };
    }
    public static System.Drawing.Font GdiFont(string family, float pixels, int style) {
        try { return new System.Drawing.Font(family ?? "Arial", pixels, (FontStyle)style, GraphicsUnit.Pixel); }
        catch (Exception) { return new System.Drawing.Font("Arial", pixels, (FontStyle)style, GraphicsUnit.Pixel); }
    }
}

// Metin ekleme ve düzenleme penceresi: yazı, yazı tipi, boyut, kalın/italik/altı çizili ve renk.
static class TextDialog {
    static readonly string[] Common = { "Arial", "Calibri", "Cambria", "Segoe UI", "Times New Roman", "Georgia", "Verdana", "Tahoma", "Trebuchet MS", "Courier New", "Consolas", "Comic Sans MS" };
    static readonly Color[] Swatches = { Color.Black, Color.FromArgb(64, 64, 64), Color.FromArgb(31, 78, 161), Color.FromArgb(196, 30, 58), Color.FromArgb(22, 128, 61), Color.FromArgb(230, 120, 0), Color.FromArgb(111, 66, 193), Color.White };

    public static TextStyle Show(IWin32Window owner, string title, string initial, TextStyle start, bool canDelete) {
        var result = start.Copy();
        result.Text = initial ?? "";
        result.Delete = false;
        var ui = new System.Drawing.Font("Segoe UI", 10);
        using (var dialog = new Form { Text = title, Font = ui, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(560, 380), MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false }) {
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var names = Common.Where(installed.Contains).Concat(installed.Where(n => !Common.Contains(n, StringComparer.OrdinalIgnoreCase)).OrderBy(n => n)).ToList();
            if (!names.Contains(result.Font, StringComparer.OrdinalIgnoreCase)) names.Insert(0, result.Font);

            var fontBox = new ComboBox { Left = 16, Top = 14, Width = 230, DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 16 };
            fontBox.Items.AddRange(names.ToArray());
            fontBox.SelectedItem = names.First(n => String.Equals(n, result.Font, StringComparison.OrdinalIgnoreCase));
            var sizeBox = new NumericUpDown { Left = 256, Top = 14, Width = 70, Minimum = 4, Maximum = 300, DecimalPlaces = 1, Increment = 1, Value = (decimal)Math.Max(4, Math.Min(300, result.Points)) };
            var sizeLabel = new Label { Left = 330, Top = 18, Width = 26, Text = "pt" };
            var bold = new CheckBox { Left = 362, Top = 13, Width = 38, Height = 30, Text = "K", Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Font = new System.Drawing.Font(ui, FontStyle.Bold), Checked = (result.Style & 1) != 0 };
            var italic = new CheckBox { Left = 404, Top = 13, Width = 38, Height = 30, Text = "İ", Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Font = new System.Drawing.Font(ui, FontStyle.Italic), Checked = (result.Style & 2) != 0 };
            var underline = new CheckBox { Left = 446, Top = 13, Width = 38, Height = 30, Text = "A", Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Font = new System.Drawing.Font(ui, FontStyle.Underline), Checked = (result.Style & 4) != 0 };
            var tips = new ToolTip();
            tips.SetToolTip(bold, "Kalın"); tips.SetToolTip(italic, "İtalik"); tips.SetToolTip(underline, "Altı çizili"); tips.SetToolTip(sizeBox, "Yazı boyutu (punto)");

            var colorLabel = new Label { Left = 16, Top = 58, Width = 50, Text = "Renk" };
            var controls = new List<Control> { fontBox, sizeBox, sizeLabel, bold, italic, underline, colorLabel };
            var swatchButtons = new List<Button>();
            int x = 70;
            foreach (var c in Swatches) {
                var swatch = new Button { Left = x, Top = 53, Width = 30, Height = 30, BackColor = c, FlatStyle = FlatStyle.Flat, Tag = c };
                swatch.FlatAppearance.BorderColor = Color.Silver;
                swatchButtons.Add(swatch); controls.Add(swatch); x += 36;
            }
            var more = new Button { Left = x + 4, Top = 53, Width = 80, Height = 30, Text = "Diğer…" };
            controls.Add(more);

            var text = new TextBox { Left = 16, Top = 98, Width = 528, Height = 216, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Text = result.Text, BackColor = Color.White };
            controls.Add(text);
            var ok = new SoftButton { Text = "Tamam", DialogResult = DialogResult.OK, Left = 440, Top = 330, Width = 104, Height = 34 };
            var cancel = new SoftButton { Text = "Vazgeç", DialogResult = DialogResult.Cancel, Left = 330, Top = 330, Width = 96, Height = 34 };
            controls.Add(ok); controls.Add(cancel);
            Button delete = null;
            if (canDelete) {
                delete = new SoftButton { Text = "Yazıyı sil", Left = 16, Top = 330, Width = 110, Height = 34, ForeColor = Color.FromArgb(176, 30, 50) };
                delete.Click += delegate { result.Delete = true; dialog.DialogResult = DialogResult.OK; };
                controls.Add(delete);
            }
            dialog.Controls.AddRange(controls.ToArray());
            dialog.CancelButton = cancel;

            Action refresh = delegate {
                int style = (bold.Checked ? 1 : 0) | (italic.Checked ? 2 : 0) | (underline.Checked ? 4 : 0);
                float preview = Math.Max(9, Math.Min(30, (float)sizeBox.Value * 1.33f));
                var old = text.Font;
                text.Font = TextStyle.GdiFont(fontBox.SelectedItem as string, preview, style);
                if (old != null && old != dialog.Font) old.Dispose();
                Color color = Color.FromArgb(result.Color);
                text.ForeColor = color;
                text.BackColor = color.GetBrightness() > .85f ? Color.FromArgb(70, 70, 80) : Color.White;
                foreach (var s in swatchButtons) s.FlatAppearance.BorderSize = ((Color)s.Tag).ToArgb() == result.Color ? 3 : 1;
            };
            foreach (var s in swatchButtons) s.Click += delegate(object sender, EventArgs e) { result.Color = ((Color)((Button)sender).Tag).ToArgb(); refresh(); };
            more.Click += delegate {
                using (var picker = new ColorDialog { Color = Color.FromArgb(result.Color), FullOpen = true })
                    if (picker.ShowDialog(dialog) == DialogResult.OK) { result.Color = picker.Color.ToArgb(); refresh(); }
            };
            fontBox.SelectedIndexChanged += delegate { refresh(); };
            sizeBox.ValueChanged += delegate { refresh(); };
            bold.CheckedChanged += delegate { refresh(); };
            italic.CheckedChanged += delegate { refresh(); };
            underline.CheckedChanged += delegate { refresh(); };
            refresh();
            dialog.Shown += delegate { text.Focus(); text.SelectAll(); };

            if (dialog.ShowDialog(owner) != DialogResult.OK) return null;
            result.Text = text.Text;
            result.Font = fontBox.SelectedItem as string ?? "Arial";
            result.Points = (float)sizeBox.Value;
            result.Style = (bold.Checked ? 1 : 0) | (italic.Checked ? 2 : 0) | (underline.Checked ? 4 : 0);
            return result;
        }
    }
}

// Sayfa düzenini ve tüm işaretleri yeni bir PDF dosyasına yazar.
// Yazılar, vurgular, beyaz kutular ve çizimler sayfa içeriğine işlenir; sayfa notları PDF notu olarak eklenir.
static class PdfWriter {
    public static void Write(List<string> paths, List<PageRef> pages, string target) {
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var inputs = new Dictionary<int, PdfDocument>();
        try {
            using (var output = new PdfDocument()) {
                output.Info.Creator = "Sayfa PDF Okuyucu";
                foreach (var r in pages) {
                    PdfDocument input;
                    if (!inputs.TryGetValue(r.Src, out input)) inputs[r.Src] = input = PdfReader.Open(paths[r.Src], PdfDocumentOpenMode.Import);
                    var page = output.AddPage(input.Pages[r.Index]);
                    int original = ((page.Rotate / 90) % 4 + 4) % 4;
                    Flatten(output, page, original, r.Mark);
                    if (r.Turn != 0) page.Rotate = ((original + r.Turn) % 4) * 90;
                }
                output.Save(temp);
            }
            if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
        } finally {
            foreach (var d in inputs.Values) d.Dispose();
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    static PdfRectangle Box(PdfPage page) {
        if (page.Elements.ContainsKey("/CropBox")) {
            var crop = page.Elements.GetRectangle("/CropBox");
            if (crop.Width > 0 && crop.Height > 0) return crop;
        }
        return page.MediaBox;
    }

    static void Turn(ref double x, ref double y, int n) {
        for (int i = 0; i < n; i++) { double t = x; x = 1 - y; y = t; }
    }

    static void Flatten(PdfDocument doc, PdfPage page, int original, PageMark mark) {
        if (mark == null) return;
        var box = Box(page);
        int inverse = (4 - original) % 4;
        bool odd = original % 2 == 1;
        double wr = odd ? box.Height : box.Width, hr = odd ? box.Width : box.Height;
        // Sayfa alanındaki noktayı (punto, sol üstten) PDF kullanıcı koordinatına çevirir.
        Func<double, double, XPoint> user = (px, py) => {
            double u = px / wr, v = py / hr;
            Turn(ref u, ref v, inverse);
            return new XPoint(box.X1 + u * box.Width, box.Y2 - v * box.Height);
        };

        if (mark.Items.Count > 0 || mark.Lines.Any(l => l.Count > 0)) {
            // Asıl içerik kendi grafik durumunda kalsın; çizimlerimiz MediaBox köşesi sıfır noktası olacak şekilde yapılsın.
            var media = page.MediaBox;
            page.Contents.PrependContent().CreateStream(Encoding.ASCII.GetBytes("q\n"));
            page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes(String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "\nQ\nq 1 0 0 1 {0} {1} cm\n", media.X1, media.Y1)));
            using (var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append)) {
                XPoint o = user(0, 0), ex = user(1, 0), ey = user(0, 1);
                var toUser = new XMatrix(ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X - media.X1, o.Y - media.Y1);
                // PDFsharp sayfayı y ekseni aşağı bakacak şekilde (0, sayfa yüksekliği) üzerinden çevirir.
                var view = new XMatrix(1, 0, 0, -1, 0, gfx.PageSize.Height);
                view.Invert();
                gfx.MultiplyTransform(toUser * view);

                foreach (var item in mark.Items) {
                    var rect = new XRect(item.X * wr, item.Y * hr, item.W * wr, item.H * hr);
                    if (item.Kind == EditItem.Highlight) gfx.DrawRectangle(new XSolidBrush(XColor.FromArgb(110, 255, 230, 0)), rect);
                    else if (item.Kind == EditItem.Cover) gfx.DrawRectangle(XBrushes.White, rect);
                    else if (item.Kind == EditItem.Text) {
                        double size = Math.Max(1, item.Size * hr);
                        var font = PdfFont(item.Font, size, item.Style);
                        var brush = new XSolidBrush(XColor.FromArgb(item.Color));
                        double y = rect.Y;
                        foreach (var line in EditItem.Lines(item.Body)) {
                            if (line.Length > 0) gfx.DrawString(line, font, brush, new XPoint(rect.X, y), XStringFormats.TopLeft);
                            y += size * EditItem.LineGap;
                        }
                    }
                }
                double width = Math.Min(wr, hr) * .004;
                var pen = new XPen(XColors.Indigo, width) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round };
                foreach (var line in mark.Lines) {
                    if (line.Count == 0) continue;
                    var points = line.Select(p => new XPoint(p.X * wr, p.Y * hr)).ToArray();
                    if (points.Length == 1) gfx.DrawEllipse(new XSolidBrush(XColors.Indigo), points[0].X - width / 2, points[0].Y - width / 2, width, width);
                    else gfx.DrawLines(pen, points);
                }
            }
            page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes("\nQ\n"));
        }
        if (!String.IsNullOrWhiteSpace(mark.Note)) {
            var pos = user(.035 * wr, .04 * hr);
            page.Annotations.Add(new PdfTextAnnotation { Contents = mark.Note, Rectangle = new PdfRectangle(new XPoint(pos.X, pos.Y - 18), new XPoint(pos.X + 18, pos.Y)), Icon = PdfTextAnnotationIcon.Note });
        }
    }

    static XFont PdfFont(string family, double size, int style) {
        var options = new XPdfFontOptions(PdfFontEncoding.Unicode);
        try { return new XFont(family ?? "Arial", size, (XFontStyle)style, options); }
        catch (Exception) { return new XFont("Arial", size, (XFontStyle)style, options); }
    }
}
