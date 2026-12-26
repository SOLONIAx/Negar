using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Negar
{
    // One question per dialog. Browsing and editing stay in GalleryForm.
    internal sealed class PlaylistForm : NegarWindow
    {
        readonly Library lib;
        readonly float scale;
        readonly Font body=new Font("Segoe UI",10), heading=new Font("Segoe UI Semibold",14);
        int D(int n){return (int)Math.Round(n*scale);}

        PlaylistForm(Form owner, Library library,string title,int height)
        {
            lib=library;
            Text=title;
            Icon=owner.Icon;
            Opacity=owner.Opacity;
            ShowInTaskbar=MinimizeBox=MaximizeBox=false;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            BackColor=MainForm.Ink;
            ForeColor=MainForm.White;
            Font=body;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            ClientSize=new Size(D(430),D(height));
            Caption(title,17,32,true);
            CancelButton=Action("Cancel",176,height-59,105,delegate{DialogResult=DialogResult.Cancel;},false);
        }

        Label Caption(string text,int top,int height,bool large=false)
        {
            var c=new Label {Text=text,UseMnemonic=false,AutoEllipsis=true,Font=large?heading:body,
                ForeColor=large?MainForm.White:MainForm.Soft,Bounds=new Rectangle(D(21),D(top),D(388),D(height))};
            Controls.Add(c);
            return c;
        }
        SoftButton Action(string text,int x,int y,int width,Action run,bool primary)
        {
            var b=new SoftButton{Text=text,Bounds=new Rectangle(D(x),D(y),D(width),D(38))};
            if(primary)
            {
                b.BackColor=MainForm.Accent;
                b.ForeColor=MainForm.Ink;
                b.FlatAppearance.MouseOverBackColor=MainForm.Highlight;
            }
            b.Click+=delegate{run();};
            Controls.Add(b);
            return b;
        }

        public static Album NameAlbum(Form owner, Library lib,Album existing=null,bool adding=false)
        {
            using(var f=new PlaylistForm(owner,lib,existing==null?"Create playlist":"Rename playlist",224))
            {
                var help=f.Caption("Choose a name you’ll recognize, like Morning walks.",54,43);
                var input=new TextBox{Text=existing==null?"":existing.Name,MaxLength=48,AccessibleName="Playlist name",
                    BorderStyle=BorderStyle.None,ForeColor=MainForm.White,BackColor=MainForm.PanelColor,
                    Bounds=new Rectangle(f.D(34),f.D(109),f.D(362),f.D(30))};
                f.Controls.Add(input);
                f.Paint+=delegate(object s,PaintEventArgs e){
                    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                    MainForm.Box(e.Graphics,new Rectangle(f.D(22),f.D(96),f.D(386),f.D(44)),f.D(9),MainForm.PanelColor,MainForm.Line);
                };
                f.AcceptButton=f.Action(adding?"Create & add":existing==null?"Create":"Save",289,165,120,delegate{
                    string name=input.Text.Trim();
                    if(name.Length==0 || name.Any(char.IsControl) ||
                        lib.Choices.Where(n=>existing==null || n!=existing.Name)
                            .Concat(new[]{"Playlists","Gallery","Photo gallery","Settings","Recent","All photos","Imports"})
                            .Contains(name,StringComparer.OrdinalIgnoreCase))
                    {
                        help.ForeColor=MainForm.Lilac;
                        help.Text=name.Length==0?"Enter a playlist name.":"Choose a different name from any theme or playlist.";
                        input.Focus();
                        return;
                    }
                    f.DialogResult=DialogResult.OK;
                },true);
                f.Shown+=delegate{input.Focus();input.SelectAll();};
                if(f.ShowDialog(owner)!=DialogResult.OK)return null;
                if(existing==null){existing=new Album();lib.Albums.Add(existing);}
                else if(lib.Selection==existing.Name)lib.Selection=input.Text.Trim();
                existing.Name=input.Text.Trim();
                return existing;
            }
        }

        public static bool Delete(Form owner,Library lib,Album album)
        {
            using(var f=new PlaylistForm(owner,lib,"Delete playlist",208))
            {
                f.Caption("Delete “"+album.Name+"”? Your original files, favorites and other playlists will stay intact.",55,88);
                f.Action("Delete",289,149,120,delegate{f.DialogResult=DialogResult.OK;},false).ForeColor=Color.LightSalmon;
                f.AcceptButton=f.CancelButton;
                if(f.ShowDialog(owner)!=DialogResult.OK)return false;
                if(lib.Selection==album.Name){lib.Selection="Discover";lib.Running=false;lib.ManualPreview=true;}
                lib.Albums.Remove(album);
                return true;
            }
        }

        public static Album Pick(Form owner,Library lib,Photo photo)
        {
            Album destination=null;
            if(lib.Albums.Count==0)destination=NameAlbum(owner,lib,null,true);
            else using(var f=new PlaylistForm(owner,lib,"Add to playlist",396))
            {
                f.Caption(photo.Title,53,28);
                var list=new ListBox { Name="PlaylistChoices",AccessibleName="Choose a playlist",IntegralHeight=false,
                    BorderStyle=BorderStyle.None,BackColor=MainForm.Ink,ForeColor=MainForm.White,
                    DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=f.D(41),Bounds=new Rectangle(f.D(21),f.D(88),f.D(388),f.D(211))};
                list.Items.AddRange(lib.Albums.ToArray());
                f.Controls.Add(list);
                list.DrawItem+=delegate(object sender,DrawItemEventArgs e){
                    if(e.Index<0)return;
                    var item=(Album)list.Items[e.Index];
                    var r=e.Bounds;
                    bool active=list.SelectedIndex==e.Index;
                    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var brush=new SolidBrush(MainForm.Ink))e.Graphics.FillRectangle(brush,r);
                    if(active)MainForm.Box(e.Graphics,Rectangle.Inflate(r,-1,-1),f.D(9),MainForm.Selected,Color.Transparent);
                    MainForm.Glyph(e.Graphics,"folder",MainForm.Accent,f.D(12),r.Y+f.D(11),f.D(18));
                    MainForm.Write(e.Graphics,item.Name,f.body,MainForm.White,new Rectangle(f.D(42),r.Y,r.Width-f.D(155),r.Height),false);
                    string count=item.Keys.Contains(photo.Key)?"Already added":item.Keys.Count+(item.Keys.Count==1?" photo":" photos");
                    MainForm.Write(e.Graphics,count,f.body,MainForm.Soft,new Rectangle(r.Right-f.D(112),r.Y,f.D(110),r.Height),true);
                };
                f.Action("+ Create playlist",20,337,148,delegate{
                    destination=NameAlbum(f,lib,null,true);
                    if(destination!=null)f.DialogResult=DialogResult.OK;
                },false).ForeColor=MainForm.Accent;
                var add=f.Action("Add photo",289,337,120,delegate{
                    destination=list.SelectedItem as Album;
                    if(destination!=null)f.DialogResult=DialogResult.OK;
                },true);
                f.AcceptButton=add;
                list.SelectedIndexChanged+=delegate{add.Enabled=list.SelectedIndex>=0 && !((Album)list.SelectedItem).Keys.Contains(photo.Key);};
                list.DoubleClick+=delegate{add.PerformClick();};
                list.SelectedIndex=Math.Max(0,lib.Albums.FindIndex(a=>!a.Keys.Contains(photo.Key)));
                f.Shown+=delegate{list.Focus();};
                if(f.ShowDialog(owner)!=DialogResult.OK)return null;
            }
            if(destination!=null && !destination.Keys.Contains(photo.Key))destination.Keys.Add(photo.Key);
            return destination;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing){body.Dispose();heading.Dispose();}
        }
    }
}
