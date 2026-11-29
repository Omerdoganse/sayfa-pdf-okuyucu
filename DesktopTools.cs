using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Serialization;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Drawing;

class InkMark : PdfAnnotation { }
public class PageMark {
    public int Page;
    public string Note;
    public List<List<PointF>> Lines = new List<List<PointF>>();
}
public class SoftButton : Button {
    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        using (var path = new GraphicsPath()) {
            int r = Math.Min(16, Math.Min(Width,Height));
            if(r < 1) return;
            path.AddArc(0,0,r,r,180,90); path.AddArc(Width-r,0,r,r,270,90);
            path.AddArc(Width-r,Height-r,r,r,0,90); path.AddArc(0,Height-r,r,r,90,90);
            path.CloseFigure();
            var old = Region; Region = new Region(path); if(old != null) old.Dispose();
        }
    }
    public SoftButton() { BackColor = Color.White; ForeColor = Color.FromArgb(54,44,77); }
}
partial class Sayfa {
    Button pen, note, undo, split;
    string sourcePath;
    List<PageMark> marks = new List<PageMark>();
    List<PointF> stroke;
    int displayed = -1;
    bool drawing;
    double wheelX, wheelY;
    DateTime lastTurn;
    static Assembly ResolveLibrary(object sender, ResolveEventArgs args) {
        if(new AssemblyName(args.Name).Name != "PdfSharp") return null;
        using(var s=typeof(Sayfa).Assembly.GetManifestResourceStream("PdfSharp.dll"))
        using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}
    }
    static string MarksPath(string path) {
        var info = new FileInfo(path);
        string id = info.FullName.ToUpperInvariant()+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks;
        using(var hash = System.Security.Cryptography.SHA256.Create()) {
            var key = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sayfa","Notlar",key+".xml");
        }
    }
    static List<PageMark> ReadMarks(string path) {
        string file = MarksPath(path);
        if(!File.Exists(file)) return new List<PageMark>();
        using(var input=File.OpenRead(file)) return (List<PageMark>)new XmlSerializer(typeof(List<PageMark>)).Deserialize(input);
    }
    void SaveMarks() {
        try {
            string file=MarksPath(sourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp=file+"."+Guid.NewGuid().ToString("N");
            try {
                using(var output=File.Create(temp)) new XmlSerializer(typeof(List<PageMark>)).Serialize(output,marks);
                if(File.Exists(file)) File.Replace(temp,file,null); else File.Move(temp,file);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        } catch(Exception ex){MessageBox.Show(this,"İşaretler kaydedilemedi. "+ex.Message,"Sayfa");}
        UpdateTools(true); sheet.Invalidate();
    }
    PageMark Mark(bool create) {
        var m=marks.Find(x=>x.Page==number);
        if(m==null && create){m=new PageMark{Page=number}; marks.Add(m);}
        return m;
    }
    void SetupTools() {
        pen=Add("Kalem",delegate {drawing=!drawing; UpdateTools(true);});
        note=Add("Not ekle",delegate {
            var m=Mark(false);
            string value=Prompt("Sayfa notu","Sayfa "+(number+1)+" için not",m==null?"":m.Note,true);
            if(value!=null){Mark(true).Note=value;SaveMarks();}
        });
        undo=Add("Çizgiyi geri al",delegate {var m=Mark(false); if(m!=null && m.Lines.Count>0){m.Lines.RemoveAt(m.Lines.Count-1);SaveMarks();}});
        split=Add("PDF böl",delegate {ExportPages();});
        sheet.MouseDown += delegate(object s,MouseEventArgs e){
            if(!drawing || displayed!=number || e.Button!=MouseButtons.Left)return;
            stroke=new List<PointF>{Normalized(e.Location)}; sheet.Capture=true;sheet.Invalidate();
        };
        sheet.MouseMove += delegate(object s,MouseEventArgs e){if(stroke!=null){stroke.Add(Normalized(e.Location));sheet.Invalidate();}};
        sheet.MouseUp += delegate {if(stroke!=null){Mark(true).Lines.Add(stroke);stroke=null;sheet.Capture=false;SaveMarks();}};
        sheet.MouseCaptureChanged += delegate {if(!sheet.Capture && stroke!=null){stroke=null;sheet.Invalidate();}};
        sheet.Paint += delegate(object s,PaintEventArgs e){
            if(displayed!=number)return;
            var m=Mark(false);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            if(m!=null) foreach(var line in m.Lines) PaintLine(e.Graphics,line);
            if(stroke!=null)PaintLine(e.Graphics,stroke);
            if(m!=null && !String.IsNullOrWhiteSpace(m.Note)){
                var rect=new Rectangle(10,10,Math.Min(300,Math.Max(10,sheet.Width-20)),48);
                e.Graphics.FillRectangle(Brushes.LemonChiffon,rect);
                TextRenderer.DrawText(e.Graphics,m.Note,Font,rect,Color.DarkSlateGray,TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
        };
        Application.AddMessageFilter(this);
        FormClosed+=delegate {Application.RemoveMessageFilter(this);};
    }
    void UpdateTools(bool ready){
        pen.Enabled=note.Enabled=split.Enabled=ready;
        var m=ready?Mark(false):null;
        undo.Enabled=m!=null && m.Lines.Count>0;
        note.Text=m!=null && !String.IsNullOrWhiteSpace(m.Note)?"Notu düzenle":"Not ekle";
        pen.BackColor=drawing?Color.MediumPurple:Color.White;
        sheet.Cursor=drawing?Cursors.Cross:Cursors.Default;
    }
    static PointF Turn(PointF p,int n){
        for(int i=0;i<n;i++)p=new PointF(1-p.Y,p.X);
        return p;
    }
    PointF Normalized(Point p){
        return Turn(new PointF(Math.Max(0,Math.Min(1,(float)p.X/sheet.Width)),Math.Max(0,Math.Min(1,(float)p.Y/sheet.Height))),(4-angle)%4);
    }
    void PaintLine(Graphics g,List<PointF> line){
        if(line.Count==0)return;
        var points=line.Select(p=>Turn(p,angle)).Select(p=>new PointF(p.X*sheet.Width,p.Y*sheet.Height)).ToArray();
        float width=Math.Max(1,Math.Min(sheet.Width,sheet.Height)*.004f);
        using(var ink=new Pen(Color.Indigo,width)){
            ink.StartCap=ink.EndCap=LineCap.Round;ink.LineJoin=LineJoin.Round;
            if(points.Length==1)g.FillEllipse(Brushes.Indigo,points[0].X-width/2,points[0].Y-width/2,width,width);
            else g.DrawLines(ink,points);
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        if(document!=null){
            if(keys==Keys.Right || keys==Keys.Down || keys==Keys.PageDown){MovePage(1);return true;}
            if(keys==Keys.Left || keys==Keys.Up || keys==Keys.PageUp){MovePage(-1);return true;}
        }
        return base.ProcessCmdKey(ref msg,keys);
    }
    public bool PreFilterMessage(ref Message msg){
        if(document==null || !ContainsFocus || (msg.Msg!=0x20A && msg.Msg!=0x20E) || !desk.ClientRectangle.Contains(desk.PointToClient(Cursor.Position)))return false;
        bool horizontal=msg.Msg==0x20E || (ModifierKeys & Keys.Shift)!=0;
        int delta=(short)(msg.WParam.ToInt64()>>16);
        if((ModifierKeys & Keys.Control)!=0){Zoom(delta>0?1.1:1/1.1);return true;}
        int step=msg.Msg==0x20E?delta:-delta;
        Point scroll=desk.AutoScrollPosition;
        if(horizontal?desk.HorizontalScroll.Visible:desk.VerticalScroll.Visible){
            desk.AutoScrollPosition=new Point(-scroll.X+(horizontal?step:0),-scroll.Y+(horizontal?0:step));return true;
        }
        if(horizontal)wheelX+=step;else wheelY+=step;
        double distance=horizontal?wheelX:wheelY;
        if(Math.Abs(distance)>=120){
            if(DateTime.UtcNow-lastTurn>TimeSpan.FromMilliseconds(350)){MovePage(Math.Sign(distance));lastTurn=DateTime.UtcNow;}
            wheelX=wheelY=0;
        }
        return true;
    }
    string Prompt(string title,string label,string initial,bool multi){
        using(var dialog=new Form{Text=title,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(420,multi?235:152),MaximizeBox=false,MinimizeBox=false}){
            var text=new TextBox{Left=16,Top=49,Width=388,Height=multi?122:30,Multiline=multi,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None,Text=initial};
            var ok=new SoftButton{Text=multi?"Kaydet":"Devam",DialogResult=DialogResult.OK,Left=300,Top=dialog.ClientSize.Height-48,Width=104,Height=34};
            var cancel=new SoftButton{Text="Vazgeç",DialogResult=DialogResult.Cancel,Left=190,Top=ok.Top,Width=96,Height=34};
            dialog.Controls.AddRange(new Control[]{new Label{Text=label,Left=16,Top=14,Width=390,Height=29},text,ok,cancel});
            dialog.CancelButton=cancel;if(!multi)dialog.AcceptButton=ok;
            dialog.Shown+=delegate{text.Focus();};
            return dialog.ShowDialog(this)==DialogResult.OK?text.Text:null;
        }
    }
    static List<int> Selection(string value,int count){
        var result=new List<int>();var seen=new HashSet<int>();
        foreach(string part in value.Split(',')){
            string[] range=part.Split('-');int a,b;
            if(range.Length>2 || !int.TryParse(range[0],out a))throw new FormatException();
            b=a;if(range.Length==2 && !int.TryParse(range[1],out b))throw new FormatException();
            if(a<1 || b<a || b>count)throw new FormatException();
            for(int i=a;i<=b;i++)if(seen.Add(i))result.Add(i-1);
        }
        return result;
    }
    void ExportPages(){
        string value=(number+1).ToString();List<int> pages;
        while(true){
            value=Prompt("PDF böl","Sayfaları seç (ör. 1, 3-5)   •   Toplam "+document.PageCount,value,false);
            if(value==null)return;
            try {pages=Selection(value,(int)document.PageCount);break;} catch(FormatException){MessageBox.Show(this,"Geçerli sayfa numaraları veya aralıkları gir.");}
        }
        using(var save=new SaveFileDialog{Filter="PDF belgesi|*.pdf",DefaultExt="pdf",FileName=Path.GetFileNameWithoutExtension(sourcePath)+" - seçim.pdf"}){
            if(save.ShowDialog(this)!=DialogResult.OK)return;
            if(String.Equals(sourcePath,save.FileName,StringComparison.OrdinalIgnoreCase)){MessageBox.Show(this,"Yeni PDF için başka bir dosya adı seç.");return;}
            try {WritePages(sourcePath,save.FileName,pages,marks);status.Text="PDF kaydedildi  •  "+save.FileName;}
            catch(Exception ex){MessageBox.Show(this,"PDF kaydedilemedi. "+ex.Message,"Sayfa");}
        }
    }
    static void WritePages(string source,string target,List<int> pages,List<PageMark> notes){
        string temp=target+"."+Guid.NewGuid().ToString("N");
        try{
            using(var input=PdfReader.Open(source,PdfDocumentOpenMode.Import))
            using(var output=new PdfSharp.Pdf.PdfDocument()){
                foreach(int i in pages){
                    var page=output.AddPage(input.Pages[i]);
                    var mark=notes.Find(m=>m.Page==i);if(mark==null)continue;
                    var box=page.CropBox;if(box.Width<=0 || box.Height<=0)box=page.MediaBox;
                    int inverse=(4-((page.Rotate/90%4+4)%4))%4;
                    Func<PointF,XPoint> coord=point=>{var p=Turn(point,inverse);return new XPoint(box.X1+p.X*box.Width,box.Y2-p.Y*box.Height);};
                    if(!String.IsNullOrWhiteSpace(mark.Note)){
                        var pos=coord(new PointF(.035f,.04f));
                        page.Annotations.Add(new PdfTextAnnotation{Contents=mark.Note,Rectangle=new PdfRectangle(new XPoint(pos.X,pos.Y-18),new XPoint(pos.X+18,pos.Y)),Icon=PdfTextAnnotationIcon.Note});
                    }
                    foreach(var line in mark.Lines){
                        if(line.Count==0)continue;
                        var ink=new InkMark();ink.Elements.SetName("/Subtype","/Ink");
                        var points=new PdfArray(output);
                        foreach(var p in line){var q=coord(p);points.Elements.Add(new PdfReal(q.X));points.Elements.Add(new PdfReal(q.Y));}
                        if(line.Count==1){var q=coord(line[0]);points.Elements.Add(new PdfReal(q.X+.1));points.Elements.Add(new PdfReal(q.Y+.1));}
                        var strokes=new PdfArray(output);strokes.Elements.Add(points);ink.Elements["/InkList"]=strokes;
                        ink.Rectangle=box;ink.Color=XColors.Indigo;
                        var border=new PdfDictionary(output);border.Elements.SetReal("/W",Math.Min(box.Width,box.Height)*.004);ink.Elements["/BS"]=border;
                        page.Annotations.Add(ink);
                    }
                }
                output.Save(temp);
            }
            if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
}
