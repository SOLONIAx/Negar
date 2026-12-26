using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Negar
{
    internal sealed class SettingsForm : NegarWindow
    {
        static readonly Color Ink=MainForm.Ink, Card=MainForm.PanelColor,
            White=MainForm.White, Soft=MainForm.Soft, Accent=MainForm.Accent;
        readonly float zoom;
        readonly SoftButton fill,fit,reset;
        readonly SoftButton[] nav=new SoftButton[4];
        readonly Panel[] pages=new Panel[4];
        readonly Panel sample;
        readonly Label title,description;
        readonly string[] captions={"Wallpaper","Adjustments","Rotation","App & sources"};
        readonly string[] help={
            "Choose how each photo fits your screen.",
            "Edits are saved for this photo only. Other photos keep their own colors.",
            "Choose how often Negar changes your wallpaper.",
            "Control how Negar starts and where it finds wallpapers."};
        readonly CheckBox startup,offline;
        readonly NumericUpDown interval;
        readonly TrackBar[] sliders=new TrackBar[4];
        readonly LivePhoto preview;
        readonly Font regular=new Font("Segoe UI",10), bold=new Font("Segoe UI Semibold",10),
            heading=new Font("Segoe UI Semibold",18), small=new Font("Segoe UI",9);

        public bool RestoreRequested {get;private set;}
        public Framing Mode {get;private set;}
        public bool Startup {get{return startup.Checked;}}
        public bool LocalOnly {get{return offline.Checked;}}
        public int Minutes {get{return (int)interval.Value;}}
        public Adjustments Adjustments
        {
            get {return new Adjustments {Brightness=sliders[0].Value,Contrast=sliders[1].Value,
                Saturation=sliders[2].Value,Warmth=sliders[3].Value};}
        }

        int D(int n){return (int)Math.Round(n*zoom);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(D(x),D(y),D(w),D(h));}
        Panel Pane(Control parent,int x,int y,int w,int h,Color color)
        {
            var pane=new Panel {Bounds=Box(x,y,w,h),BackColor=color};
            parent.Controls.Add(pane);
            return pane;
        }
        Label LabelAt(Control parent,string text,int x,int y,int w,int h,Font font,Color color)
        {
            var label=new Label{Text=text,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,
                Bounds=Box(x,y,w,h),UseMnemonic=false};
            parent.Controls.Add(label);
            return label;
        }
        SoftButton AddButton(Control parent,string name,string text,int x,int y,int w,int h)
        {
            var b=new SoftButton{Name="Settings"+name,Text=text,Bounds=Box(x,y,w,h),Font=bold,FlatStyle=FlatStyle.Flat,
                BackColor=Card,ForeColor=White,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=MainForm.Line;
            parent.Controls.Add(b);
            return b;
        }
        // A native checkbox retains its keyboard controls and checked state for screen readers.
        sealed class Switch : CheckBox
        {
            public Switch(){DoubleBuffered=true;AutoSize=false;Cursor=Cursors.Hand;}
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g=e.Graphics;
                g.Clear(BackColor);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                int h=Height*2/3,w=h*2,pad=Math.Max(2,h/7),left=Width-w-3,top=(Height-h)/2;
                MainForm.Box(g,new Rectangle(left,top,w,h),h/2,Checked?Accent:MainForm.Line,Color.Transparent);
                using(var brush=new SolidBrush(Checked?Ink:White))
                    g.FillEllipse(brush,left+pad+(Checked?w-h:0),top+pad,h-pad*2,h-pad*2);
                MainForm.Write(g,Text,Font,ForeColor,new Rectangle(0,0,left,Height),false);
                if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1),White,Ink);
            }
        }
        CheckBox Option(Control parent,string name,string text,string detail,int y,bool on)
        {
            var b=new Switch{Name="Settings"+name,Text=text,AccessibleDescription=detail,Checked=on,Font=bold,
                Bounds=new Rectangle(0,D(y),parent.Width,D(34)),ForeColor=White,BackColor=Ink};
            parent.Controls.Add(b);
            LabelAt(parent,detail,0,y+35,(int)(parent.Width/zoom)-58,43,regular,Soft).TextAlign=ContentAlignment.TopLeft;
            return b;
        }
        static void Highlight(Button b,bool active)
        {
            b.BackColor=active?MainForm.Selected:b.Parent.BackColor==MainForm.Rail?MainForm.Rail:Card;
            b.ForeColor=active?Accent:White;
            b.AccessibleDescription=active?"Selected":"";
        }
        void Choose(Framing choice)
        {
            Mode=choice;
            Highlight(fill,choice==Framing.Fill);
            Highlight(fit,choice==Framing.Fit);
            fill.Text=(choice==Framing.Fill?"✓   ":"")+"Fill";
            fit.Text=(choice==Framing.Fit?"✓   ":"")+"Fit";
            if(Visible)preview.LoadFrame(Mode);
        }
        void ShowPage(int index)
        {
            SuspendLayout();
            for(int i=0;i<pages.Length;i++)
            {
                Highlight(nav[i],index==i);
                pages[i].Visible=index==i;
            }
            title.Text=captions[index];
            description.Text=help[index];
            sample.Visible=index<2;
            reset.Visible=index==1;
            ResumeLayout();
        }
        public void FocusInterval()
        {
            ShowPage(2);
            interval.Focus();
            interval.Select(0,interval.Text.Length);
        }
        void AddSlider(Control parent,int index,string name,int initial,int width,int stride)
        {
            int y=index*stride;
            LabelAt(parent,name,0,y,width-60,24,bold,White);
            var value=LabelAt(parent,"",width-60,y,60,24,bold,Accent);
            value.Name="Settings"+name+"Value";
            value.TextAlign=ContentAlignment.MiddleRight;
            var slider=new TrackBar{Name="Settings"+name,AccessibleName=name,AutoSize=false,
                Minimum=-100,Maximum=100,SmallChange=1,LargeChange=10,TickStyle=TickStyle.None,
                BackColor=parent.BackColor,Bounds=Box(0,y+25,width,30),
                Value=Math.Max(-100,Math.Min(100,initial)),Cursor=Cursors.Hand};
            sliders[index]=slider;
            value.Text=slider.Value.ToString("+0;-0;0");
            slider.ValueChanged+=delegate
            {
                value.Text=slider.Value.ToString("+0;-0;0");
                preview.Invalidate();
            };
            parent.Controls.Add(slider);
        }

        public SettingsForm(Controller c)
        {
            Text="Settings  ·  Negar";Icon=c.Icon;
            Font=regular;BackColor=Ink;ForeColor=White;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=MaximizeBox=MinimizeBox=false;
            using(var g=Graphics.FromHwnd(IntPtr.Zero)) zoom=g.DpiX/96f;
            var work=Screen.FromPoint(Cursor.Position).WorkingArea;
            bool compact=work.Width<D(924) || work.Height<D(570);
            int w=compact?776:890,h=compact?444:496,rail=compact?180:202,pad=compact?22:30;
            int x=rail+pad,width=w-x-pad,top=compact?91:108,body=h-top-84;
            int photoWidth=compact?292:344,photoHeight=photoWidth*9/16;
            int right=photoWidth+pad,column=width-right;
            ClientSize=new Size(Math.Min(D(w),work.Width-D(34)),Math.Min(D(h),work.Height-D(65)));
            AutoScroll=true;
            AutoScrollMinSize=new Size(D(w),D(h));

            var side=Pane(this,0,0,rail,h,MainForm.Rail);
            LabelAt(side,"Settings",20,18,rail-27,40,heading,White);
            LabelAt(side,"DISPLAY",21,83,rail-30,22,small,MainForm.Lilac);
            LabelAt(side,"PREFERENCES",21,232,rail-30,22,small,MainForm.Lilac);
            string[] keys={"General","Photo","Rotation","App"};
            string[] icons={"screen","view","clock","settings"};
            for(int i=0;i<nav.Length;i++)
            {
                int index=i;
                var b=AddButton(side,keys[i],captions[i],10,109+i*46+(i>=2?57:0),rail-20,42);
                nav[i]=b;
                b.TextAlign=ContentAlignment.MiddleLeft;
                b.Padding=new Padding(D(12),0,0,0);
                b.Symbol=icons[i];
                b.Click+=delegate {ShowPage(index);};
            }
            var defaults=AddButton(side,"Defaults","Restore defaults",10,h-60,rail-20,40);
            defaults.ForeColor=MainForm.Lilac;
            defaults.Click+=delegate{Restore();};
            title=LabelAt(this,"",x,18,width,40,heading,White);
            description=LabelAt(this,"",x,56,width,24,regular,Soft);
            sample=Pane(this,x,top,photoWidth,body,Ink);
            preview=new LivePhoto(this,c.Current==null?null:c.Current.File,c.PreviewSize)
                {Bounds=Box(0,0,photoWidth,photoHeight),Name="SettingsPreview",AccessibleName="Live photo preview"};
            sample.Controls.Add(preview);
            LabelAt(sample,"Live preview",0,photoHeight+10,photoWidth,22,bold,MainForm.Lilac);
            LabelAt(sample,"To update your desktop now, save and choose Set wallpaper on Home.",
                0,photoHeight+35,photoWidth,body-photoHeight-35,small,Soft).TextAlign=ContentAlignment.TopLeft;

            var layout=pages[0]=Pane(this,x+right,top,column,body,Ink);
            fill=AddButton(layout,"Fill","Fill",0,0,column,42);
            fit=AddButton(layout,"Fit","Fit",0,116,column,42);
            fill.Click+=delegate{Choose(Framing.Fill);};
            fit.Click+=delegate{Choose(Framing.Fit);};
            LabelAt(layout,"Cover the whole screen. Some edges may be cropped.",0,49,column,61,regular,Soft).TextAlign=ContentAlignment.TopLeft;
            LabelAt(layout,"Show the entire photo. Soft margins fill any extra space.",0,165,column,61,regular,Soft).TextAlign=ContentAlignment.TopLeft;
            Choose(c.Mode);
            Shown+=delegate{preview.LoadFrame(Mode);};

            var adjustments=pages[1]=Pane(this,x+right,top,column,body,Ink);
            var saved=c.Adjustments;
            adjustments.Enabled=c.Current!=null;
            if(c.Current==null)help[1]="Choose a photo on Home to edit its colors.";
            int stride=body/4;
            AddSlider(adjustments,0,"Brightness",saved.Brightness,column,stride);
            AddSlider(adjustments,1,"Contrast",saved.Contrast,column,stride);
            AddSlider(adjustments,2,"Saturation",saved.Saturation,column,stride);
            AddSlider(adjustments,3,"Warmth",saved.Warmth,column,stride);

            var rotation=pages[2]=Pane(this,x,top,width,body,Ink);
            LabelAt(rotation,"Change wallpaper every",0,0,188,36,bold,White);
            interval=new NumericUpDown{Name="SettingsMinutes",Minimum=1,Maximum=10080,Value=c.Minutes,
                Font=regular,BackColor=Card,ForeColor=White,BorderStyle=BorderStyle.FixedSingle,
                TextAlign=HorizontalAlignment.Center,Bounds=Box(191,6,104,31),AccessibleName="Interval in minutes"};
            rotation.Controls.Add(interval);
            LabelAt(rotation,"minutes",305,0,83,36,regular,White);
            LabelAt(rotation,"Enter 1 to 10,080 minutes or pick a common interval.",0,39,width,25,regular,Soft);
            int[] lengths={30,50,60,120,1440};
            string[] times={"30 min","50 min","1 hour","2 hours","1 day"};
            int slot=(width+10)/times.Length;
            for(int i=0;i<lengths.Length;i++)
            {
                int minutes=lengths[i];
                var preset=AddButton(rotation,"Every"+minutes,times[i],slot*i,79,slot-10,39);
                preset.Click+=delegate {interval.Value=minutes;};
                interval.ValueChanged+=delegate {Highlight(preset,interval.Value==minutes);};
                Highlight(preset,interval.Value==minutes);
            }
            Pane(rotation,0,146,width,1,MainForm.Line);
            LabelAt(rotation,c.Running?"Rotation is on":"Rotation is paused",0,166,width,30,bold,Accent).Name="SettingsRotationState";
            var rotationHint=LabelAt(rotation,c.Running?"Pause rotation from Home whenever you want to keep a photo.":
                "Saving an interval keeps rotation paused. Start it from Home.",0,198,width,43,regular,Soft);
            rotationHint.Name="SettingsRotationHint";rotationHint.TextAlign=ContentAlignment.TopLeft;

            var app=pages[3]=Pane(this,x,top,width,body,Ink);
            LabelAt(app,"WINDOWS STARTUP",0,0,width,23,small,MainForm.Lilac);
            startup=Option(app,"Startup","Start at sign-in","Open Negar in the system tray when you sign in to Windows.",25,c.Startup);
            Pane(app,0,114,width,1,MainForm.Line);
            LabelAt(app,"PHOTO SOURCES",0,135,width,23,small,MainForm.Lilac);
            offline=Option(app,"Offline","Use saved photos only","Use your library and included wallpapers without downloading new photos.",160,c.LocalOnly);

            Pane(this,x,h-79,width,1,MainForm.Line);
            reset=AddButton(this,"Reset","Reset to neutral",x,h-60,155,40);
            reset.Enabled=c.Current!=null;
            reset.Click+=delegate{foreach(var slider in sliders)slider.Value=0;};
            var cancel=AddButton(this,"Cancel","Cancel",w-pad-258,h-60,103,40);
            cancel.DialogResult=DialogResult.Cancel;
            var save=AddButton(this,"Save","Save settings",w-pad-144,h-60,144,40);
            save.FlatAppearance.MouseOverBackColor=MainForm.Highlight;
            save.BackColor=Accent;save.ForeColor=Ink;save.DialogResult=DialogResult.OK;
            AcceptButton=save;CancelButton=cancel;
            ShowPage(0);
        }

        void Restore()
        {
            using(var f=new NegarWindow{Text="Restore defaults",Icon=Icon,BackColor=Ink,ForeColor=White,
                ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,Opacity=Opacity,Font=regular,
                FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
                AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(D(458),D(264))})
            {
                LabelAt(f,"Restore all settings?",22,12,414,43,heading,White);
                LabelAt(f,"Saving will clear all photo adjustments, reset your theme mix and return to Discover with Fill and a two-hour timer. Rotation, offline mode and sign-in startup will turn off.",
                    23,60,412,95,regular,White).TextAlign=ContentAlignment.TopLeft;
                LabelAt(f,"Your files, favorites, history, playlists and current desktop will stay intact.",23,152,410,48,regular,Soft).TextAlign=ContentAlignment.TopLeft;
                var cancel=AddButton(f,"Keep","Cancel",172,206,106,38);
                cancel.DialogResult=DialogResult.Cancel;
                var confirm=AddButton(f,"ConfirmDefaults","Restore defaults",286,206,150,38);
                confirm.ForeColor=MainForm.Lilac;
                confirm.DialogResult=DialogResult.OK;
                f.AcceptButton=cancel;f.CancelButton=cancel;
                if(f.ShowDialog(this)!=DialogResult.OK)return;
            }
            RestoreRequested=true;
            foreach(var slider in sliders)slider.Value=0;
            Choose(Framing.Fill);
            interval.Value=120;
            startup.Checked=offline.Checked=false;
            Controls.Find("SettingsRotationState",true)[0].Text="Rotation will pause";
            Controls.Find("SettingsRotationHint",true)[0].Text="Choose Start on Home to resume after saving.";
            for(int i=0;i<help.Length;i++)help[i]="Defaults restored in preview. Save to confirm or cancel to keep your settings.";
            ShowPage(0);
        }

        // Decode once per framing change, then recolor a bounded neutral proxy at paint time.
        sealed class LivePhoto : Control
        {
            readonly SettingsForm owner;
            readonly string file;
            readonly Size screen;
            Bitmap image;
            Framing requested,rendered;
            bool loading;
            public LivePhoto(SettingsForm owner,string file,Size screen)
            {
                this.owner=owner;this.file=file;this.screen=screen;
                DoubleBuffered=true;BackColor=MainForm.Rail;
            }
            public async void LoadFrame(Framing mode)
            {
                requested=mode;
                if(file==null || loading || (image!=null && rendered==mode))return;
                loading=true;
                Invalidate();
                try
                {
                    while(!IsDisposed && !Disposing && (image==null || rendered!=requested))
                    {
                        var frame=requested;
                        var result=await Task.Run(()=>PreviewCache.Frame(file,screen,frame,default(Adjustments)));
                        if(IsDisposed || Disposing || frame!=requested){result.Dispose();continue;}
                        if(image!=null)image.Dispose();
                        image=result;rendered=frame;
                    }
                }
                catch(Exception error)
                {
                    if(!(error is IOException || error is InvalidDataException || error is UnauthorizedAccessException || error is ArgumentException ||
                         error is OutOfMemoryException || error is System.Runtime.InteropServices.ExternalException))throw;
                }
                finally
                {
                    loading=false;
                    if(!IsDisposed && !Disposing)Invalidate();
                }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.Clear(Ink);
                using(var path=MainForm.Round(ClientRectangle,owner.D(10)))
                    e.Graphics.SetClip(path);
                using(var background=new SolidBrush(MainForm.Rail))
                    e.Graphics.FillRectangle(background,ClientRectangle);
                if(image==null || rendered!=requested)
                {
                    var message=file==null?"Select a photo on the home screen to preview adjustments.":
                        loading?"Loading preview…":"Photo unavailable. Try another photo.";
                    TextRenderer.DrawText(e.Graphics,message,Font,Rectangle.Inflate(ClientRectangle,-12,0),Soft,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
                    return;
                }
                var scale=Math.Min(1,Math.Min(Width/(double)image.Width,Height/(double)image.Height));
                int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
                using(var attrs=new ImageAttributes())
                {
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    owner.Adjustments.Configure(attrs);
                    e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
                    e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    e.Graphics.DrawImage(image,new Rectangle((Width-w)/2,(Height-h)/2,w,h),
                        0,0,image.Width,image.Height,GraphicsUnit.Pixel,attrs);
                }
            }
            protected override void Dispose(bool disposing)
            {
                if(disposing && image!=null){image.Dispose();image=null;}
                base.Dispose(disposing);
            }
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing){regular.Dispose();bold.Dispose();heading.Dispose();small.Dispose();}
        }
    }
}
