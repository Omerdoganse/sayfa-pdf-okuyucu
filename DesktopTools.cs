using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Serialization;

public class PageMark {
    public int Page;
    public string Note;
    public List<List<PointF>> Lines = new List<List<PointF>>();
    public List<EditItem> Items = new List<EditItem>();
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
enum Tool { None, Pen, Text, Replace, Highlight, Cover, Erase }

partial class Sayfa {
    Button pen, note, undo, split, editToggle, pagesButton, saveButton;
    Button textTool, replaceTool, highlightTool, coverTool, eraseTool;
    readonly Label hint = new Label();
    readonly ContextMenuStrip pageMenu = new ContextMenuStrip();
    string sourcePath;
    List<PageMark> marks = new List<PageMark>();
    readonly List<KeyValuePair<PageMark,object>> history = new List<KeyValuePair<PageMark,object>>();
    List<PointF> stroke;
    PointF? dragStart; PointF dragNow;
    EditItem moving; PointF moveFrom, moveOrigin; bool moved, pressing;
    int displayed = -1;
    Tool tool;
    TextStyle lastStyle = new TextStyle();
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
        try {
            string file = MarksPath(path);
            if(!File.Exists(file)) return new List<PageMark>();
            using(var input=File.OpenRead(file)) return (List<PageMark>)new XmlSerializer(typeof(List<PageMark>)).Deserialize(input);
        } catch(Exception) { return new List<PageMark>(); }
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
        UpdateTools(Ready); sheet.Invalidate();
    }
    // Ana belgedeki sayfaların işaretleri diske kaydedilir; sonradan eklenen PDF sayfalarınınki yalnızca bellekte tutulur.
    PageMark Mark(bool create) {
        if(!Ready) return null;
        var p=Cur;
        if(p.Mark==null && p.Src==0) p.Mark=marks.Find(x=>x.Page==p.Index);
        if(p.Mark==null && create){
            p.Mark=new PageMark{Page=p.Index};
            if(p.Src==0) marks.Add(p.Mark); else { dirty=true; UpdateTitle(); }
        }
        return p.Mark;
    }

    void SetupTools() {
        pen=Add("Kalem",delegate {SetTool(tool==Tool.Pen?Tool.None:Tool.Pen);});
        note=Add("Not ekle",delegate {
            var m=Mark(false);
            string value=Prompt("Sayfa notu","Sayfa "+(number+1)+" için not",m==null?"":m.Note,true);
            if(value!=null){Mark(true).Note=value;SaveMarks();}
        });
        undo=Add("Geri al",delegate {Undo();});
        editToggle=Add("✎ Düzenle",delegate {
            editBar.Visible=!editBar.Visible;
            if(!editBar.Visible && tool!=Tool.Pen) SetTool(Tool.None);
            else if(editBar.Visible && tool==Tool.None) SetTool(Tool.Text);
            UpdateTools(Ready); sheet.Invalidate();
        });
        pagesButton=Add("Sayfalar ▾",delegate {pageMenu.Show(pagesButton,new Point(0,pagesButton.Height));});
        split=Add("PDF böl",delegate {ExportPages();});
        saveButton=Add("Kaydet",delegate {SaveEdited(true);});

        textTool=Add(editBar,"Metin ekle",delegate {SetTool(Tool.Text);});
        replaceTool=Add(editBar,"Yazıyı değiştir",delegate {SetTool(Tool.Replace);});
        highlightTool=Add(editBar,"Vurgula",delegate {SetTool(Tool.Highlight);});
        coverTool=Add(editBar,"Beyaz kutu",delegate {SetTool(Tool.Cover);});
        eraseTool=Add(editBar,"Sil",delegate {SetTool(Tool.Erase);});
        hint.AutoSize=true; hint.Padding=new Padding(10,8,0,0); hint.ForeColor=Color.FromArgb(90,80,110);
        editBar.Controls.Add(hint);

        pageMenu.Items.Add("Sayfayı sağa döndür",null,delegate {TurnPage(1);});
        pageMenu.Items.Add("Sayfayı sola döndür",null,delegate {TurnPage(3);});
        pageMenu.Items.Add(new ToolStripSeparator());
        var earlier=pageMenu.Items.Add("Sayfayı öne taşı",null,delegate {MoveCurrent(-1);});
        var later=pageMenu.Items.Add("Sayfayı arkaya taşı",null,delegate {MoveCurrent(1);});
        pageMenu.Items.Add(new ToolStripSeparator());
        var remove=pageMenu.Items.Add("Sayfayı sil",null,delegate {DeleteCurrent();});
        pageMenu.Items.Add(new ToolStripSeparator());
        pageMenu.Items.Add("Sona PDF ekle…",null,delegate {AddPdf();});
        pageMenu.Opening+=delegate {
            earlier.Enabled=Ready && number>0;
            later.Enabled=Ready && number+1<pages.Count;
            remove.Enabled=Ready && pages.Count>1;
        };

        sheet.MouseDown += delegate(object s,MouseEventArgs e){
            if(displayed!=number || e.Button!=MouseButtons.Left || !Ready)return;
            var p=Normalized(e.Location);
            if(tool==Tool.Pen){stroke=new List<PointF>{p}; sheet.Capture=true;sheet.Invalidate();}
            else if(tool==Tool.Highlight || tool==Tool.Cover || tool==Tool.Replace){dragStart=p;dragNow=p;sheet.Capture=true;sheet.Invalidate();}
            else if(tool==Tool.Text){
                var m=Mark(false);
                moving=m==null?null:m.Items.LastOrDefault(i=>i.Kind==EditItem.Text && Hit(i,p));
                moveFrom=p; moved=false; pressing=true;
                if(moving!=null) moveOrigin=new PointF(moving.X,moving.Y);
            }
            else if(tool==Tool.Erase) EraseAt(p);
        };
        sheet.MouseMove += delegate(object s,MouseEventArgs e){
            if(stroke!=null){stroke.Add(Normalized(e.Location));sheet.Invalidate();}
            else if(dragStart!=null){dragNow=Normalized(e.Location);sheet.Invalidate();}
            else if(moving!=null && pressing){
                var p=Normalized(e.Location);
                float dx=p.X-moveFrom.X, dy=p.Y-moveFrom.Y;
                if(moved || Math.Abs(dx)>.004f || Math.Abs(dy)>.004f){
                    moved=true;
                    moving.X=Math.Max(0,Math.Min(1-moving.W,moveOrigin.X+dx));
                    moving.Y=Math.Max(0,Math.Min(1-moving.H,moveOrigin.Y+dy));
                    sheet.Invalidate();
                }
            }
        };
        sheet.MouseUp += delegate(object s,MouseEventArgs e){
            if(stroke!=null){var m=Mark(true);m.Lines.Add(stroke);history.Add(new KeyValuePair<PageMark,object>(m,stroke));stroke=null;sheet.Capture=false;SaveMarks();}
            else if(dragStart!=null){
                var r=Rect(dragStart.Value,dragNow); dragStart=null; sheet.Capture=false; sheet.Invalidate();
                if(r.Width<.004f || r.Height<.003f) return;
                if(tool==Tool.Replace) ReplaceText(r);
                else AddItem(new EditItem{Kind=tool==Tool.Highlight?EditItem.Highlight:EditItem.Cover,X=r.X,Y=r.Y,W=r.Width,H=r.Height});
            }
            else if(tool==Tool.Text && pressing){
                pressing=false;
                var item=moving; moving=null;
                if(item!=null && moved) SaveMarks();
                else if(item!=null) EditText(item);
                else NewText(moveFrom);
            }
        };
        sheet.MouseCaptureChanged += delegate {
            if(!sheet.Capture && (stroke!=null || dragStart!=null)){stroke=null;dragStart=null;sheet.Invalidate();}
        };
        sheet.Paint += delegate(object s,PaintEventArgs e){
            if(displayed!=number || !Ready)return;
            var m=Mark(false);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
            SizeF size=BaseSize();
            var state=g.Save();
            using(var transform=BaseToSheet()) g.MultiplyTransform(transform);
            if(m!=null) foreach(var item in m.Items) PaintItem(g,item,size);
            if(dragStart!=null){
                var r=Rect(dragStart.Value,dragNow);
                var px=new RectangleF(r.X*size.Width,r.Y*size.Height,r.Width*size.Width,r.Height*size.Height);
                if(tool==Tool.Highlight) using(var b=new SolidBrush(Color.FromArgb(110,255,230,0))) g.FillRectangle(b,px);
                else g.FillRectangle(Brushes.White,px);
                using(var p=new Pen(Color.MediumPurple,1){DashStyle=DashStyle.Dash}) g.DrawRectangle(p,px.X,px.Y,px.Width,px.Height);
            }
            g.Restore(state);
            if(m!=null) foreach(var line in m.Lines) PaintLine(g,line);
            if(stroke!=null)PaintLine(g,stroke);
            if(m!=null && !String.IsNullOrWhiteSpace(m.Note)){
                var rect=new Rectangle(10,10,Math.Min(300,Math.Max(10,sheet.Width-20)),48);
                g.FillRectangle(Brushes.LemonChiffon,rect);
                TextRenderer.DrawText(g,m.Note,Font,rect,Color.DarkSlateGray,TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
        };
        Application.AddMessageFilter(this);
        FormClosed+=delegate {Application.RemoveMessageFilter(this);};
    }

    void SetTool(Tool value){
        tool=value; stroke=null; dragStart=null; moving=null; pressing=false;
        if(tool!=Tool.None && tool!=Tool.Pen && !editBar.Visible) editBar.Visible=true;
        UpdateTools(Ready); sheet.Invalidate();
    }
    void UpdateTools(bool ready){
        foreach(var b in new[]{pen,note,split,editToggle,pagesButton,saveButton,textTool,replaceTool,highlightTool,coverTool,eraseTool}) b.Enabled=ready;
        var m=ready?Mark(false):null;
        undo.Enabled=m!=null && (m.Lines.Count>0 || m.Items.Count>0);
        note.Text=m!=null && !String.IsNullOrWhiteSpace(m.Note)?"Notu düzenle":"Not ekle";
        Highlight(pen,tool==Tool.Pen); Highlight(textTool,tool==Tool.Text); Highlight(replaceTool,tool==Tool.Replace);
        Highlight(highlightTool,tool==Tool.Highlight); Highlight(coverTool,tool==Tool.Cover); Highlight(eraseTool,tool==Tool.Erase);
        Highlight(editToggle,editBar.Visible);
        saveButton.Text=dirty?"Kaydet ●":"Kaydet";
        sheet.Cursor=tool==Tool.None?Cursors.Default:tool==Tool.Text?Cursors.IBeam:tool==Tool.Erase?Cursors.Hand:Cursors.Cross;
        hint.Text=tool==Tool.Text?"Yazı eklemek için sayfaya tıkla. Eklediğin yazıya tıklayarak metnini, yazı tipini, boyutunu ve rengini değiştir; sürükleyerek taşı."
            :tool==Tool.Replace?"PDF'deki eski yazının üstünü sürükleyerek seç, yerine yazılacak metni gir."
            :tool==Tool.Highlight?"Vurgulamak istediğin alanı sürükleyerek seç."
            :tool==Tool.Cover?"Gizlemek istediğin alanın üstüne beyaz kutu çiz. Alttaki yazı dosyada kalır."
            :tool==Tool.Erase?"Silmek için bir yazıya, vurguya, kutuya veya çizgiye tıkla."
            :"Bir araç seç. Değişiklikleri yeni bir PDF olarak kaydetmek için Kaydet'e bas.";
    }
    static void Highlight(Button b,bool on){
        b.BackColor=on?Color.MediumPurple:Color.White;
        b.ForeColor=on?Color.White:Color.FromArgb(54,44,77);
    }

    // Sayfa alanı: sayfanın kendi yönündeki 0..1 koordinatları. Görünümdeki döndürme bunun üzerine uygulanır.
    static PointF Turn(PointF p,int n){
        for(int i=0;i<n;i++)p=new PointF(1-p.Y,p.X);
        return p;
    }
    PointF Normalized(Point p){
        return Turn(new PointF(Math.Max(0,Math.Min(1,(float)p.X/sheet.Width)),Math.Max(0,Math.Min(1,(float)p.Y/sheet.Height))),(4-Rot)%4);
    }
    SizeF BaseSize(){
        return Rot%2==1?new SizeF(sheet.Height,sheet.Width):new SizeF(sheet.Width,sheet.Height);
    }
    Matrix BaseToSheet(){
        var b=BaseSize(); int r=Rot;
        Func<float,float,PointF> at=(x,y)=>{var p=Turn(new PointF(x,y),r);return new PointF(p.X*sheet.Width,p.Y*sheet.Height);};
        return new Matrix(new RectangleF(0,0,Math.Max(1,b.Width),Math.Max(1,b.Height)),new[]{at(0,0),at(1,0),at(0,1)});
    }
    static RectangleF Rect(PointF a,PointF b){
        return RectangleF.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    }
    static bool Hit(EditItem i,PointF p){
        const float pad=.006f;
        return p.X>=i.X-pad && p.X<=i.X+i.W+pad && p.Y>=i.Y-pad && p.Y<=i.Y+i.H+pad;
    }
    void PaintLine(Graphics g,List<PointF> line){
        if(line.Count==0)return;
        var points=line.Select(p=>Turn(p,Rot)).Select(p=>new PointF(p.X*sheet.Width,p.Y*sheet.Height)).ToArray();
        float width=Math.Max(1,Math.Min(sheet.Width,sheet.Height)*.004f);
        using(var ink=new Pen(Color.Indigo,width)){
            ink.StartCap=ink.EndCap=LineCap.Round;ink.LineJoin=LineJoin.Round;
            if(points.Length==1)g.FillEllipse(Brushes.Indigo,points[0].X-width/2,points[0].Y-width/2,width,width);
            else g.DrawLines(ink,points);
        }
    }
    void PaintItem(Graphics g,EditItem item,SizeF size){
        var r=new RectangleF(item.X*size.Width,item.Y*size.Height,item.W*size.Width,item.H*size.Height);
        if(item.Kind==EditItem.Highlight){using(var b=new SolidBrush(Color.FromArgb(110,255,230,0))) g.FillRectangle(b,r);}
        else if(item.Kind==EditItem.Cover){
            g.FillRectangle(Brushes.White,r);
            if(editBar.Visible) using(var p=new Pen(Color.FromArgb(90,140,140,160),1){DashStyle=DashStyle.Dot}) g.DrawRectangle(p,r.X,r.Y,r.Width,r.Height);
        }
        else if(item.Kind==EditItem.Text){
            float px=Math.Max(1,item.Size*size.Height);
            using(var font=TextStyle.GdiFont(item.Font,px,item.Style))
            using(var brush=new SolidBrush(Color.FromArgb(item.Color))){
                float y=r.Y;
                foreach(var line in EditItem.Lines(item.Body)){g.DrawString(line,font,brush,r.X,y,StringFormat.GenericTypographic);y+=px*EditItem.LineGap;}
            }
            if(tool==Tool.Text && editBar.Visible) using(var p=new Pen(Color.FromArgb(120,147,112,219),1){DashStyle=DashStyle.Dot}) g.DrawRectangle(p,r.X,r.Y,r.Width,r.Height);
        }
    }
    // Yazının sayfa alanındaki genişliğini ve yüksekliğini hesaplar.
    void Measure(EditItem item){
        var size=BaseSize();
        if(size.Width<1 || size.Height<1){item.W=.2f;item.H=item.Size*EditItem.LineGap;return;}
        float px=Math.Max(1,item.Size*size.Height), width=1;
        var lines=EditItem.Lines(item.Body);
        using(var g=sheet.CreateGraphics())
        using(var font=TextStyle.GdiFont(item.Font,px,item.Style))
            foreach(var line in lines) width=Math.Max(width,g.MeasureString(line,font,int.MaxValue,StringFormat.GenericTypographic).Width);
        item.W=Math.Min(1,width/size.Width);
        item.H=Math.Min(1,(px*EditItem.LineGap*(lines.Length-1)+px*1.2f)/size.Height);
    }

    void AddItem(EditItem item){
        var m=Mark(true); m.Items.Add(item);
        history.Add(new KeyValuePair<PageMark,object>(m,item));
        SaveMarks();
    }
    void NewText(PointF at){
        var style=TextDialog.Show(this,"Metin ekle","",lastStyle,false);
        if(style==null || String.IsNullOrWhiteSpace(style.Text)) return;
        lastStyle=style;
        var item=new EditItem{Kind=EditItem.Text,X=at.X,Y=at.Y};
        style.ApplyTo(item,pagePoints);
        Measure(item);
        item.X=Math.Max(0,Math.Min(1-item.W,item.X)); item.Y=Math.Max(0,Math.Min(1-item.H,item.Y));
        AddItem(item);
    }
    void EditText(EditItem item){
        var style=TextDialog.Show(this,"Metni düzenle",item.Body,TextStyle.From(item,pagePoints),true);
        if(style==null) return;
        var m=Mark(false);
        if(style.Delete || String.IsNullOrWhiteSpace(style.Text)){ if(m!=null) m.Items.Remove(item); SaveMarks(); return; }
        lastStyle=style;
        style.ApplyTo(item,pagePoints);
        Measure(item);
        SaveMarks();
    }
    // Eski yazıyı beyaz kutuyla kapatır, yerine yeni yazıyı aynı yere koyar.
    void ReplaceText(RectangleF r){
        var start=lastStyle.Copy();
        start.Points=(float)Math.Max(4,Math.Round(r.Height*pagePoints*.78*2)/2);
        var style=TextDialog.Show(this,"Yazıyı değiştir","",start,false);
        if(style==null || String.IsNullOrWhiteSpace(style.Text)) return;
        lastStyle=style;
        var cover=new EditItem{Kind=EditItem.Cover,X=r.X,Y=r.Y,W=r.Width,H=r.Height};
        var text=new EditItem{Kind=EditItem.Text,X=r.X,Y=r.Y};
        style.ApplyTo(text,pagePoints);
        Measure(text);
        text.Y=Math.Max(0,r.Y+(r.Height-text.H)/2);
        var m=Mark(true); m.Items.Add(cover); m.Items.Add(text);
        history.Add(new KeyValuePair<PageMark,object>(m,new[]{cover,text}));
        SaveMarks();
    }
    void EraseAt(PointF p){
        var m=Mark(false); if(m==null) return;
        var item=m.Items.LastOrDefault(i=>Hit(i,p));
        if(item!=null){m.Items.Remove(item);SaveMarks();return;}
        var size=BaseSize();
        Func<PointF,float> dist=q=>{float dx=(q.X-p.X)*size.Width,dy=(q.Y-p.Y)*size.Height;return (float)Math.Sqrt(dx*dx+dy*dy);};
        var line=m.Lines.Where(l=>l.Count>0).OrderBy(l=>l.Min(dist)).FirstOrDefault();
        if(line!=null && line.Min(dist)<12){m.Lines.Remove(line);SaveMarks();}
    }
    void Undo(){
        var m=Mark(false); if(m==null) return;
        for(int i=history.Count-1;i>=0;i--){
            if(history[i].Key!=m) continue;
            object o=history[i].Value; history.RemoveAt(i);
            bool removed=false;
            if(o is EditItem) removed=m.Items.Remove((EditItem)o);
            else if(o is EditItem[]) foreach(var it in (EditItem[])o) removed|=m.Items.Remove(it);
            else removed=m.Lines.Remove((List<PointF>)o);
            if(removed){SaveMarks();return;}
        }
        if(m.Items.Count>0) m.Items.RemoveAt(m.Items.Count-1);
        else if(m.Lines.Count>0) m.Lines.RemoveAt(m.Lines.Count-1);
        else return;
        SaveMarks();
    }

    // Sayfa işlemleri: dosyaya Kaydet ile yazılır.
    void Changed(){ dirty=true; UpdateTitle(); Render(); }
    void TurnPage(int quarter){ if(!Ready) return; Cur.Turn=(Cur.Turn+quarter)%4; Changed(); }
    void MoveCurrent(int delta){
        int target=number+delta; if(!Ready || target<0 || target>=pages.Count) return;
        var p=pages[number]; pages[number]=pages[target]; pages[target]=p; number=target; Changed();
    }
    void DeleteCurrent(){
        if(!Ready || pages.Count<2) return;
        if(MessageBox.Show(this,"Sayfa "+(number+1)+" silinsin mi?\n\nKaydet'e basana kadar asıl dosyan değişmez.","Sayfayı sil",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
        pages.RemoveAt(number); number=Math.Min(number,pages.Count-1); Changed();
    }
    async void AddPdf(){
        if(!Ready) return;
        string[] files;
        using(var picker=new OpenFileDialog{Filter="PDF belgeleri (*.pdf)|*.pdf",Title="Sona eklenecek PDF'leri seç",Multiselect=true}){
            if(picker.ShowDialog(this)!=DialogResult.OK) return;
            files=picker.FileNames;
        }
        int request=openVersion, first=pages.Count;
        foreach(var file in files){
            try{
                string full=Path.GetFullPath(file);
                var doc=await LoadPdf(full);
                if(request!=openVersion || IsDisposed) return;
                int src=sources.Count;
                sources.Add(new PdfSource{Path=full,Doc=doc});
                for(int i=0;i<doc.PageCount;i++) pages.Add(new PageRef{Src=src,Index=i});
            } catch(Exception){ MessageBox.Show(this,Path.GetFileName(file)+" eklenemedi. Dosya şifreli veya hasarlı olabilir.","Sayfa"); }
        }
        if(pages.Count>first){ number=first; Changed(); status.Text=(pages.Count-first)+" sayfa eklendi. Kalıcı olması için Kaydet'e bas."; }
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        if(Ready && !(ActiveControl is TextBoxBase)){
            if(keys==Keys.Right || keys==Keys.Down || keys==Keys.PageDown){MovePage(1);return true;}
            if(keys==Keys.Left || keys==Keys.Up || keys==Keys.PageUp){MovePage(-1);return true;}
        }
        return base.ProcessCmdKey(ref msg,keys);
    }
    public bool PreFilterMessage(ref Message msg){
        if(!Ready || !ContainsFocus || (msg.Msg!=0x20A && msg.Msg!=0x20E) || !desk.ClientRectangle.Contains(desk.PointToClient(Cursor.Position)))return false;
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
        using(var dialog=new Form{Text=title,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(420,multi?235:152),MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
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
    List<string> SourcePaths(){ return sources.Select(s=>s.Path).ToList(); }
    bool IsOpenFile(string file){ return sources.Any(s=>String.Equals(s.Path,Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase)); }

    void ExportPages(){
        string value=(number+1).ToString();List<int> selected;
        while(true){
            value=Prompt("PDF böl","Sayfaları seç (ör. 1, 3-5)   •   Toplam "+pages.Count,value,false);
            if(value==null)return;
            try {selected=Selection(value,pages.Count);break;} catch(FormatException){MessageBox.Show(this,"Geçerli sayfa numaraları veya aralıkları gir.");}
        }
        using(var save=new SaveFileDialog{Filter="PDF belgesi|*.pdf",DefaultExt="pdf",FileName=Path.GetFileNameWithoutExtension(sourcePath)+" - seçim.pdf"}){
            if(save.ShowDialog(this)!=DialogResult.OK)return;
            if(IsOpenFile(save.FileName)){MessageBox.Show(this,"Yeni PDF için başka bir dosya adı seç.");return;}
            try {Cursor=Cursors.WaitCursor;PdfWriter.Write(SourcePaths(),selected.Select(i=>pages[i]).ToList(),save.FileName);status.Text="PDF kaydedildi  •  "+save.FileName;}
            catch(Exception ex){MessageBox.Show(this,"PDF kaydedilemedi. "+ex.Message,"Sayfa");}
            finally{Cursor=Cursors.Default;}
        }
    }
    // Tüm düzenlemeleri (yazılar, vurgular, kutular, çizimler, sayfa düzeni) yeni bir PDF'ye işler.
    bool SaveEdited(bool offerOpen){
        if(!Ready) return false;
        using(var save=new SaveFileDialog{Filter="PDF belgesi|*.pdf",DefaultExt="pdf",Title="Düzenlenmiş PDF'yi kaydet",FileName=Path.GetFileNameWithoutExtension(sourcePath)+" (düzenlendi).pdf"}){
            if(save.ShowDialog(this)!=DialogResult.OK) return false;
            if(IsOpenFile(save.FileName)){MessageBox.Show(this,"Açık olan PDF'nin üzerine yazılamaz. Başka bir dosya adı seç.","Sayfa");return false;}
            try{Cursor=Cursors.WaitCursor;PdfWriter.Write(SourcePaths(),pages,save.FileName);}
            catch(Exception ex){MessageBox.Show(this,"PDF kaydedilemedi. "+ex.Message,"Sayfa");return false;}
            finally{Cursor=Cursors.Default;}
            dirty=false; UpdateTitle(); UpdateTools(true);
            status.Text="Kaydedildi  •  "+save.FileName;
            if(offerOpen && MessageBox.Show(this,"PDF kaydedildi. Kaydedilen dosya açılsın mı?","Sayfa",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes) Open(save.FileName);
            return true;
        }
    }
    bool ConfirmDiscard(){
        if(!dirty) return true;
        var answer=MessageBox.Show(this,"Sayfa düzeninde kaydedilmemiş değişiklikler var (silme, taşıma, döndürme veya eklenen PDF). Kaydetmek ister misin?","Sayfa",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning);
        if(answer==DialogResult.Cancel) return false;
        if(answer==DialogResult.Yes) return SaveEdited(false);
        dirty=false;
        return true;
    }
}
