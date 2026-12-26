using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Negar
{
    internal sealed class GalleryForm : NegarWindow
    {
        readonly Library lib;
        readonly float scale;
        readonly Font label = new Font("Segoe UI Semibold", 10);
        readonly Font title = new Font("Segoe UI Semibold", 17);
        readonly Font info = new Font("Segoe UI", 9);
        readonly Panel grid = new Panel { Name = "GalleryGrid" };
        readonly VScrollBar scroll = new VScrollBar { Name = "GalleryScroll" };
        readonly Button preview, apply, playlist, play;
        readonly bool saved;
        bool InFavorites {get{return saved || (!picking && section==6);}}
        readonly List<Button> sections = new List<Button>();
        readonly HashSet<string> liked;
        readonly Dictionary<string,Photo> byKey=new Dictionary<string,Photo>();
        Button manage,addPhotos,rename,delete,import,undo,cancel,confirm,favoritesFilter;
        readonly HashSet<string> picked=new HashSet<string>();
        bool picking,importing,stop;
        int filter,removedIndex;
        string notice="",removed;
        bool Onboarding {get{return !saved && section==5;}}
        ListBox albums;
        int section,rail;
        Album Album { get { return albums==null?null:albums.SelectedItem as Album; } }
        bool InAlbum { get {return !saved && section==4 && Album!=null;} }
        public string AlbumChosen { get; private set; }
        readonly List<Button> cards = new List<Button>(), hearts = new List<Button>();
        readonly List<Photo> photos = new List<Photo>();
        readonly Dictionary<string,Bitmap> images = new Dictionary<string,Bitmap>();
        readonly HashSet<string> unavailable = new HashSet<string>();
        readonly ToolTip tip = new ToolTip();
        bool ready, loading, arranging;
        int selected, columns, pitch;
        public Photo Chosen { get; private set; }
        public bool ApplyChosen { get; private set; }
        public bool PlayChosen { get; private set; }
        int Px(int units) { return (int)Math.Round(units * scale); }
        Photo Selected { get { return selected>=0 && selected<photos.Count ? photos[selected] : null; } }

        public GalleryForm(Library library, Icon icon, bool favorites=false)
        {
            lib = library;
            saved=favorites;
            liked=new HashSet<string>(lib.Favorites);
            foreach(var photo in lib.Photos)
                if(!string.IsNullOrEmpty(photo.Key)) byKey[photo.Key]=photo;
            Text = saved?"Favorites  ·  Negar":"Gallery  ·  Negar";
            Icon = icon;
            BackColor = MainForm.Ink;
            ForeColor = MainForm.White;
            Font = label;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = false;
            DoubleBuffered = ResizeRedraw = true;
            // Do not call CreateGraphics on an unshown dialog. Creating its handle
            // during construction can change the active window before ShowDialog.
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(Px(730), work.Width), Math.Min(Px(485), work.Height));
            Size = new Size(Math.Min(Px(saved?1040:1110),work.Width-Px(20)),Math.Min(Px(740),work.Height-Px(20)));
            Controls.Add(grid);
            Controls.Add(scroll);
            scroll.ValueChanged += delegate { if (ready && !arranging) Bind(); };
            if(!saved) BuildLibrary();
            play = Add(this,"Play",saved?"Play favorites":"Play playlist",delegate { Finish("play"); });
            preview = Add(this,"Preview","Preview",delegate { Finish("preview"); });
            playlist = Add(this,"Playlist","Add to playlist",EditPhoto);
            apply = Add(this,"Apply","Set wallpaper",delegate { Finish("apply"); });
            apply.BackColor = MainForm.Accent;
            apply.ForeColor = MainForm.Ink;
            apply.FlatAppearance.MouseOverBackColor = MainForm.Highlight;
            play.ForeColor = MainForm.Accent;
            tip.SetToolTip(play,saved?"Start rotating your favorites now":"Start rotating this playlist now");
            ready=true;
            Reload(0);
        }

        Button Add(Control parent,string name,string text,Action action)
        {
            Button b = text==""?new Button():new SoftButton();
            b.Name="Gallery"+name;
            b.Text=text;
            b.FlatStyle=FlatStyle.Flat;
            b.UseMnemonic=false;
            b.BackColor=MainForm.PanelColor;
            b.ForeColor=MainForm.White;
            b.Cursor=Cursors.Hand;
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=MainForm.Line;
            b.Click+=delegate { action(); };
            parent.Controls.Add(b);
            return b;
        }

        // The Favorites window deliberately has no collection navigation.
        internal void OpenRecent()
        {
            if(saved)return;
            albums.ClearSelected();
            section=1;
            Reload(0);
        }

        internal void OpenPlaylists()
        {
            if(saved)return;
            if(lib.Albums.Count>0)albums.SelectedItem=lib.Albums.Find(a=>a.Name==lib.Selection)??lib.Albums[0];
            else {section=5;Reload(0);}
        }

        void Navigate(int index)
        {
            notice="";
            removed=null;
            if(picking)filter=index;
            else {albums.ClearSelected();section=index;}
            Reload(0);
        }

        void BuildLibrary()
        {
            string[] names={"All","Recent","Imports"}, text={"All photos","Recent","Imports"};
            for(int i=0;i<names.Length;i++)
            {
                int index=i;
                var button=Add(this,names[i],text[i],delegate{
                    Navigate(index);
                });
                button.TextAlign=ContentAlignment.MiddleLeft;
                button.Padding=new Padding(Px(10),0,0,0);
                var row=(SoftButton)button;
                row.SurfaceColor=MainForm.Rail;
                row.Symbol=new[]{"grid","clock","folder"}[i];
                sections.Add(button);
            }
            albums=new ListBox { Name="GalleryAlbums",AccessibleName="Playlists",IntegralHeight=false,
                BorderStyle=BorderStyle.None,BackColor=MainForm.Rail,ForeColor=MainForm.White,
                Font=label,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(37),Cursor=Cursors.Hand };
            albums.DrawItem+=delegate(object sender,DrawItemEventArgs e)
            {
                if(e.Index<0 || e.Index>=albums.Items.Count) return;
                var item=(Album)albums.Items[e.Index];
                bool active=e.Index==albums.SelectedIndex;
                using(var brush=new SolidBrush(MainForm.Rail))
                    e.Graphics.FillRectangle(brush,e.Bounds);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                if(active)MainForm.Box(e.Graphics,Rectangle.Inflate(e.Bounds,-1,-1),Px(9),MainForm.Selected,Color.Transparent);
                Color ink=active?MainForm.Accent:MainForm.White;
                MainForm.Glyph(e.Graphics,"list",active?ink:MainForm.Soft,Px(10),e.Bounds.Top+Px(10),Px(17));
                int countWidth=Px(36);
                MainForm.Write(e.Graphics,item.Name,label,ink,
                    new Rectangle(e.Bounds.X+Px(37),e.Bounds.Y,e.Bounds.Width-Px(37)-countWidth,e.Bounds.Height),false);
                MainForm.Write(e.Graphics,item.Keys.Count.ToString(),info,ink,
                    new Rectangle(e.Bounds.Right-countWidth,e.Bounds.Y,countWidth,e.Bounds.Height),true);
                e.DrawFocusRectangle();
            };
            albums.Items.AddRange(lib.Albums.ToArray());
            albums.SelectedIndexChanged+=delegate
            {
                if(Album==null)return;
                notice=""; removed=null; section=4;
                Reload(0);
            };
            Controls.Add(albums);
            manage=Add(this,"Manage","Create playlist",delegate{
                var a=PlaylistForm.NameAlbum(this,lib);
                if(a==null)return;
                albums.Items.Add(a);
                albums.SelectedItem=a;
            });
            ((SoftButton)manage).Symbol="add";
            manage.ForeColor=MainForm.Accent;
            addPhotos=Add(this,"AddPhotos","Add photos",delegate{Pick(true);});
            ((SoftButton)addPhotos).Symbol="add";
            rename=Add(this,"Rename","Rename",delegate{
                if(PlaylistForm.NameAlbum(this,lib,Album)==null)return;
                albums.Items[albums.SelectedIndex]=Album;
                albums.Invalidate();Invalidate();
            });
            delete=Add(this,"Delete","Delete playlist",delegate{
                if(!PlaylistForm.Delete(this,lib,Album))return;
                albums.Items.RemoveAt(albums.SelectedIndex);
                removed=null;
                OpenPlaylists();
            });
            rename.BackColor=delete.BackColor=MainForm.Ink;
            rename.ForeColor=MainForm.Soft;
            delete.ForeColor=Color.LightSalmon;
            undo=Add(this,"Undo","Undo",delegate{
                Album.Keys.Insert(Math.Min(removedIndex,Album.Keys.Count),removed);
                removed=null;notice="Photo restored.";
                Reload(removedIndex);
            });
            undo.ForeColor=MainForm.Accent;
            import=Add(this,"Import","Import photos",Import);
            ((SoftButton)import).Symbol="folder";
            cancel=Add(this,"Cancel","Cancel",delegate{Pick(false);});
            confirm=Add(this,"Confirm","Add photos",delegate{
                int index=Album.Keys.Count;
                foreach(var p in lib.Photos.AsEnumerable().Reverse())
                    if(picked.Remove(p.Key) && Usable(p) && !Album.Keys.Contains(p.Key))Album.Keys.Add(p.Key);
                Pick(false);
                notice=(Album.Keys.Count-index)==1?"1 photo added.":(Album.Keys.Count-index)+" photos added.";
                SelectIndex(index);
            });
            favoritesFilter=Add(this,"Likes","Favorites",delegate{Navigate(picking?4:6);});
            favoritesFilter.TextAlign=ContentAlignment.MiddleLeft;
            favoritesFilter.Padding=new Padding(Px(10),0,0,0);
            ((SoftButton)favoritesFilter).Symbol="heart";
            ((SoftButton)favoritesFilter).SurfaceColor=MainForm.Rail;
            foreach(var b in new[]{confirm,addPhotos}){
                b.BackColor=MainForm.Accent;b.ForeColor=MainForm.Ink;b.FlatAppearance.MouseOverBackColor=MainForm.Highlight;
            }
        }

        void SelectIndex(int index)
        {
            selected=Math.Min(index,photos.Count-1);
            if(selected>=0)SetScroll(selected/columns*pitch);
            Bind();
        }

        void Pick(bool start)
        {
            picking=start;
            filter=0;
            picked.Clear();
            removed=null;
            notice="";
            Reload(0);
        }

        void EditPhoto()
        {
            if(Selected==null)return;
            if(InAlbum)
            {
                removed=Selected.Key;
                removedIndex=Album.Keys.IndexOf(removed);
                Album.Keys.RemoveAll(k=>k==removed);
                notice="Photo removed.";
                Reload(selected);
                return;
            }
            if(!Usable(Selected))return;
            var dest=PlaylistForm.Pick(this,lib,Selected);
            if(dest==null)return;
            notice="Added to "+dest.Name+".";
            if(!saved)
            {
                if(!albums.Items.Contains(dest))albums.Items.Add(dest);
                albums.Invalidate();
                Arrange(scroll.Value);
            }
            Invalidate();
        }

        async void Import()
        {
            using(var files=new OpenFileDialog{Multiselect=true,Title="Import photos",RestoreDirectory=true,
                Filter="Photos (*.jpg, *.jpeg, *.png)|*.jpg;*.jpeg;*.png"})
            {
                if(files.ShowDialog(this)!=DialogResult.OK)return;
                await ImportFiles(files.FileNames);
            }
        }

        internal async Task ImportFiles(string[] files)
        {
            importing=true;stop=false;
            int added=0,failed=0;
            var enabled=Controls.Cast<Control>().Where(c=>c.Enabled).ToArray();
            foreach(var c in enabled)c.Enabled=false;
            try
            {
                for(int i=0;i<files.Length && !stop;i++)
                {
                    notice="Importing "+(i+1)+" of "+files.Length+"… Close to stop.";
                    Invalidate();
                    try
                    {
                        string path=files[i];
                        var photo=await Task.Run(()=>Photos.Import(path,lib.Images));
                        if(IsDisposed)return;
                        if(!byKey.ContainsKey(photo.Key)){
                            lib.Photos.Add(photo);byKey[photo.Key]=photo;added++;
                        }
                        unavailable.Remove(photo.Key);
                        if(picking && !Album.Keys.Contains(photo.Key))picked.Add(photo.Key);
                    }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is ArgumentException || ex is InvalidDataException ||
                            ex is OutOfMemoryException || ex is UnauthorizedAccessException ||
                            ex is System.Runtime.InteropServices.ExternalException))throw;
                        failed++;
                    }
                }
            }
            finally
            {
                importing=false;
                if(!IsDisposed)
                {
                    foreach(var c in enabled)c.Enabled=true;
                    Navigate(picking?0:2);
                    notice=added+" imported. "+(failed>0?failed+" unreadable. Use JPG or PNG up to 24 MB.":"Duplicates skipped.");
                    Invalidate();
                    if(stop)Close();
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(importing && e.CloseReason==CloseReason.UserClosing){stop=true;e.Cancel=true;}
            base.OnFormClosing(e);
        }

        void Finish(string action)
        {
            if(!Usable(Selected)) return;
            Chosen=Selected;
            if(InFavorites) AlbumChosen="Favorites";
            ApplyChosen=action=="apply";
            PlayChosen=action=="play";
            if(InAlbum) AlbumChosen=Album.Name;
            DialogResult=DialogResult.OK;
        }

        bool Usable(Photo p) { return p!=null && p.File!=null && !unavailable.Contains(p.Key) && File.Exists(p.File); }

        void Reload(int index)
        {
            photos.Clear();
            if(picking)
            {
                var excluded=new HashSet<string>(Album.Keys);
                foreach(var p in lib.Photos.AsEnumerable().Reverse())
                {
                    if(!excluded.Add(p.Key) || !Usable(p))continue;
                    if(filter==0 || (filter==1 && lib.History.Take(10).Contains(p.Id)) ||
                        (filter==2 && p.Provider=="Local photo") ||
                        (filter==4 && liked.Contains(p.Key)))photos.Add(p);
                }
            }
            else if(InFavorites || InAlbum)
            {
                var keys=InFavorites?lib.Favorites.AsEnumerable().Reverse():Album.Keys;
                foreach(string key in keys.Distinct())
                {
                    if(string.IsNullOrEmpty(key)) continue;
                    Photo p;
                    if(!byKey.TryGetValue(key,out p)) p=new Photo{Key=key,Title="Missing photo"};
                    photos.Add(p);
                }
            }
            else if(section==1)
            {
                foreach(string id in lib.History.Distinct().Take(10))
                {
                    var p=lib.Photos.Find(x=>x.Id==id);
                    if(p!=null) photos.Add(p);
                }
            }
            else if(!Onboarding)
            {
                photos.AddRange(lib.Photos.AsEnumerable().Reverse().Where(p=>
                    !string.IsNullOrEmpty(p.Key) && (section==0 || p.Provider=="Local photo")));
            }
            selected=Math.Min(index,photos.Count-1);
            int active=picking?filter:section;
            for(int i=0;i<sections.Count;i++)
            {
                sections[i].BackColor=i==active?MainForm.Selected:MainForm.Rail;
                sections[i].ForeColor=i==active?MainForm.Accent:MainForm.Soft;
                sections[i].AccessibleDescription=i==active?"Selected":"";
            }
            play.Visible=!picking && (InFavorites || InAlbum);
            preview.Visible=playlist.Visible=apply.Visible=!picking && photos.Count>0;
            playlist.Text=InAlbum?"Remove from playlist":"Add to playlist";
            if(!saved)
            {
                confirm.Visible=cancel.Visible=picking;
                favoritesFilter.BackColor=InFavorites || (picking && filter==4)?MainForm.Selected:MainForm.Rail;
                favoritesFilter.ForeColor=InFavorites || (picking && filter==4)?MainForm.Accent:MainForm.Soft;
                manage.Visible=!picking;
                addPhotos.Visible=rename.Visible=delete.Visible=InAlbum && !picking;
                undo.Visible=InAlbum && removed!=null;
                import.Visible=picking || (!InAlbum && !Onboarding && !InFavorites);
                albums.Invalidate();
            }
            play.Text=InFavorites?"Play favorites":"Play playlist";
            if(!saved)tip.SetToolTip(play,InFavorites?"Start rotating your favorites now":"Start rotating this playlist now");
            Arrange(index==0 ? 0 : scroll.Value);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(ready && WindowState!=FormWindowState.Minimized) Arrange(scroll.Value);
        }

        void Arrange(int offset)
        {
            if(arranging || !ready || ClientSize.Height<Px(200) || ClientSize.Width<Px(300)) return;
            arranging=true;
            try
            {
                int w=ClientSize.Width,h=ClientSize.Height,m=Px(20),gap=Px(8),b=Px(38);
                rail=saved?0:Math.Min(Px(210),w/4);
                if(!saved)
                {
                    int inset=Px(12),width=rail-inset*2;
                    for(int i=0;i<sections.Count;i++)
                        sections[i].SetBounds(inset,Px(61)+(i==0?0:i+1)*Px(37),width,Px(36));
                    favoritesFilter.SetBounds(inset,Px(98),width,Px(36));
                    manage.SetBounds(inset,Px(251),width,b);
                    albums.SetBounds(inset,Px(298),width,Math.Max(Px(1),h-Px(311)));
                    albums.Visible=!picking && albums.Items.Count>0;
                    import.SetBounds(w-m-Px(154),m,Px(154),b);
                    rename.SetBounds(w-m-Px(213),Px(70),Px(80),Px(32));
                    delete.SetBounds(w-m-Px(130),Px(70),Px(130),Px(32));
                    undo.SetBounds(rail+m+Px(107),Px(70),Px(65),Px(32));
                    confirm.SetBounds(w-m-Px(160),h-m-b,Px(160),b);
                    cancel.SetBounds(confirm.Left-gap-Px(94),h-m-b,Px(94),b);
                }
                play.SetBounds(w-m-Px(149),m,Px(149),b);
                if(!saved)addPhotos.SetBounds(play.Left-gap-Px(135),m,Px(135),b);
                bool compact=w-rail<Px(630);
                int aw=Px(compact?119:143),pw=Px(InAlbum?171:compact?127:148),vw=Px(compact?78:96);
                apply.SetBounds(w-m-aw,h-m-b,aw,b);
                playlist.SetBounds(apply.Left-gap-pw,apply.Top,pw,b);
                preview.SetBounds(playlist.Left-gap-vw,apply.Top,vw,b);
                int top=Px(InAlbum && !picking?114:84);
                grid.SetBounds(rail+m,top,w-rail-2*m,Math.Max(Px(50),apply.Top-top-Px(33)));
                if(Onboarding)
                    manage.SetBounds(rail+(w-rail-Px(188))/2,grid.Top+grid.Height/2+Px(54),Px(188),Px(44));
                if(!saved)
                {
                    ((SoftButton)manage).SurfaceColor=Onboarding?MainForm.Ink:MainForm.Rail;
                    manage.BackColor=Onboarding?MainForm.Accent:MainForm.PanelColor;
                    manage.ForeColor=Onboarding?MainForm.Ink:MainForm.Accent;
                    manage.FlatAppearance.MouseOverBackColor=Onboarding?MainForm.Highlight:MainForm.Line;
                }
                if(InAlbum && !picking && photos.Count==0)
                    addPhotos.SetBounds(rail+(w-rail-Px(170))/2,grid.Top+grid.Height/2+Px(54),Px(170),Px(44));
                columns=Math.Max(2,Math.Min(6,grid.Width/Px(216)));
                int cell=grid.Width/columns;
                pitch=Math.Max(Px(143),Math.Min(Px(232),cell*9/16+Px(52)));
                int extent=((photos.Count+columns-1)/columns)*pitch;
                scroll.SetBounds(w-m-SystemInformation.VerticalScrollBarWidth,grid.Top,SystemInformation.VerticalScrollBarWidth,grid.Height);
                scroll.Visible=extent>grid.Height;
                scroll.Maximum=Math.Max(extent-1,0);
                scroll.LargeChange=Math.Max(1,grid.Height);
                scroll.SmallChange=Math.Max(1,pitch/3);
                scroll.Value=Math.Min(offset,Math.Max(0,extent-grid.Height));
                if(extent>grid.Height) grid.Width-=scroll.Width+gap;
                int needed=Math.Min(photos.Count,columns*((grid.Height+pitch-1)/pitch+1));
                while(cards.Count<needed) BuildCard(cards.Count);
            }
            finally {arranging=false;}
            Bind();
        }

        void BuildCard(int slot)
        {
            var card=Add(grid,"Card"+slot,"",delegate
            {
                if(At(slot)==null) return;
                if(!InAlbum)notice="";
                if(picking)
                {
                    if(!Usable(At(slot)))return;
                    string key=At(slot).Key;
                    if(!picked.Remove(key))picked.Add(key);
                    notice="";
                }
                selected=Index(slot);
                RefreshActions();
                grid.Invalidate(true);
            });
            var heart=Add(card,"Heart"+slot,"",delegate
            {
                var p=At(slot);
                if(p==null) return;
                if(liked.Remove(p.Key)) lib.Favorites.RemoveAll(key=>key==p.Key);
                else if(Usable(p)) {liked.Add(p.Key);lib.Favorites.Add(p.Key);}
                if(InFavorites) Reload(Index(slot));
                else Bind();
            });
            card.Paint+=delegate(object sender,PaintEventArgs e){ DrawCard(e.Graphics,slot); };
            heart.Paint+=delegate(object sender,PaintEventArgs e)
            {
                var p=At(slot);
                if(p==null) return;
                bool active=liked.Contains(p.Key);
                int d=Px(20);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                MainForm.Glyph(e.Graphics,active?"loved":"heart",active?MainForm.Lilac:MainForm.Soft,
                    (heart.Width-d)/2,(heart.Height-d)/2,d);
            };
            cards.Add(card);
            hearts.Add(heart);
        }

        int Index(int slot) { return (scroll.Value/pitch)*columns+slot; }
        Photo At(int slot)
        {
            if(pitch<1) return null;
            int index=Index(slot);
            return index<photos.Count?photos[index]:null;
        }

        // Recycle a few rows of real buttons even for a library with thousands of photos.
        void Bind()
        {
            if(!ready || pitch<=0 || columns<=0) return;
            int gap=Px(12),cw=(grid.Width+gap)/columns-gap;
            for(int i=0;i<cards.Count;i++)
            {
                int y=(i/columns)*pitch-scroll.Value%pitch;
                var card=cards[i];
                var heart=hearts[i];
                var p=At(i);
                card.Visible=p!=null && y<grid.Height && y+pitch>0;
                if(p==null || y>=grid.Height || y+pitch<=0) continue;
                card.SetBounds((i%columns)*(cw+gap),y,cw,pitch-gap);
                heart.SetBounds(cw-Px(42),card.Height-Px(39),Px(38),Px(35));
                card.AccessibleName="Select "+p.Title;
                heart.Visible=!picking;
                card.AccessibleDescription=picking?(picked.Contains(p.Key)?"Selected for playlist":"Select for playlist"):"";
                heart.Enabled=liked.Contains(p.Key)||Usable(p);
                heart.AccessibleName=(liked.Contains(p.Key)?"Unlike ":"Like ")+p.Title;
                tip.SetToolTip(card,p.Title+"  ·  "+p.Width+" × "+p.Height);
                tip.SetToolTip(heart,heart.AccessibleName);
            }
            RefreshActions();
            grid.Invalidate(true);
            LoadVisible();
        }

        void RefreshActions()
        {
            bool valid=Usable(Selected);
            apply.Enabled=preview.Enabled=valid && !importing;
            playlist.Enabled=(valid || (InAlbum && Selected!=null)) && !importing;
            if(picking)
            {
                confirm.Text=picked.Count==0?"Add photos":picked.Count==1?"Add 1 photo":"Add "+picked.Count+" photos";
                confirm.Enabled=picked.Count>0 && !importing;
                for(int i=0;i<cards.Count;i++)
                    if(At(i)!=null)cards[i].AccessibleDescription=picked.Contains(At(i).Key)?"Selected for playlist":"Select for playlist";
            }
            play.Enabled=valid && (InFavorites || InAlbum);
            grid.Visible=photos.Count>0;
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if(key==Keys.Escape)
            {
                if(importing)stop=true;
                else if(picking)Pick(false);
                else DialogResult=DialogResult.Cancel;
                return true;
            }
            if(key==Keys.Home || key==Keys.End || key==Keys.PageDown || key==Keys.PageUp)
            {
                SetScroll(key==Keys.Home ? 0 : key==Keys.End ? scroll.Maximum :
                    scroll.Value+(key==Keys.PageDown?1:-1)*scroll.LargeChange);
                return true;
            }
            return base.ProcessCmdKey(ref msg,key);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if(ready) SetScroll(scroll.Value-(e.Delta*pitch/120));
        }

        void SetScroll(int y)
        {
            scroll.Value=Math.Max(0,Math.Min(y,scroll.Maximum+1-scroll.LargeChange));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LoadVisible();
        }

        // A single decoder always takes its next job from the current viewport.
        // Old thumbnail bitmaps are discarded when scrolling away from a row.
        async void LoadVisible()
        {
            if(loading || !Visible || !ready) return;
            loading=true;
            try
            {
                while(ready && Visible)
                {
                    var visible=new HashSet<string>();
                    Photo next=null;
                    for(int i=0;i<cards.Count;i++)
                    {
                        if(!cards[i].Visible) continue;
                        var p=At(i);
                        if(p==null) continue;
                        visible.Add(p.Key);
                        if(!Usable(p)) unavailable.Add(p.Key);
                        else if(next==null && !images.ContainsKey(p.Key)) next=p;
                    }
                    if(images.Count>Math.Max(24,visible.Count*2))
                    {
                        foreach(string key in images.Keys.Where(key=>!visible.Contains(key)).ToArray())
                        { images[key].Dispose();images.Remove(key); }
                    }
                    if(next==null) break;
                    Bitmap image=null;
                    try { image=await Task.Run(()=>PreviewCache.Thumbnail(next.File)); }
                    catch(Exception ex)
                    {
                        if(!(ex is IOException || ex is ArgumentException || ex is OutOfMemoryException ||
                             ex is UnauthorizedAccessException || ex is InvalidDataException ||
                             ex is System.Runtime.InteropServices.ExternalException)) throw;
                        if(ready) unavailable.Add(next.Key);
                    }
                    if(!ready || !Visible){if(image!=null) image.Dispose();break;}
                    if(image!=null) images[next.Key]=image;
                    grid.Invalidate(true);
                    RefreshActions();
                }
            }
            finally {loading=false;}
        }

        void DrawCard(Graphics g,int slot)
        {
            var p=At(slot);
            if(p==null) return;
            var card=cards[slot];
            int w=card.Width,h=card.Height-Px(43);
            if(w<1 || h<1) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(MainForm.Ink);
            var bounds=new Rectangle(1,1,w-2,card.Height-2);
            var original=g.Save();
            using(var path=MainForm.Round(bounds,Px(11)))
            {
                g.SetClip(path);
                using(var brush=new SolidBrush(MainForm.PanelColor))g.FillRectangle(brush,bounds);
            }
            Bitmap image;
            if(images.TryGetValue(p.Key,out image))
            {
                double ratio=Math.Min(1,Math.Max((double)w/image.Width,(double)h/image.Height));
                int dw=Math.Max(1,(int)Math.Round(image.Width*ratio)),dh=Math.Max(1,(int)Math.Round(image.Height*ratio));
                var state=g.Save();
                g.SetClip(new Rectangle(0,0,w,h),CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(image,(w-dw)/2,(h-dh)/2,dw,dh);
                g.Restore(state);
            }
            else MainForm.Write(g,unavailable.Contains(p.Key)?"Photo unavailable":"Loading…",info,MainForm.Soft,new Rectangle(0,0,w,h),true);
            MainForm.Write(g,p.Title??"Untitled",label,MainForm.White,new Rectangle(Px(11),h,w-Px(55),card.Height-h),false);
            g.Restore(original);
            bool active=picking?picked.Contains(p.Key):Index(slot)==selected;
            if(active || card.Focused)
            {
                using(var pen=new Pen(active?MainForm.Accent:MainForm.Lilac,Px(2)))
                using(var path=MainForm.Round(bounds,Px(11)))g.DrawPath(pen,path);
            }
            if(picking)
            {
                int x=w-Px(34),y=h+Px(11);
                using(var brush=new SolidBrush(active?MainForm.Accent:MainForm.Rail))
                using(var line=new Pen(active?MainForm.Accent:MainForm.Soft,Px(1)))
                using(var tick=new Pen(MainForm.Ink,Px(2)))
                {
                    g.FillEllipse(brush,x,y,Px(20),Px(20));
                    g.DrawEllipse(line,x,y,Px(20),Px(20));
                    if(active)g.DrawLines(tick,new[]{new Point(x+Px(5),y+Px(10)),new Point(x+Px(9),y+Px(14)),new Point(x+Px(16),y+Px(6))});
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!ready) return;
            int w=ClientSize.Width,h=ClientSize.Height,m=Px(20);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(saved)
            {
                using(var brush=new LinearGradientBrush(new Point(-1,0),new Point(w+1,0),MainForm.Selected,BackColor))
                {
                    brush.Blend=new Blend {Factors=new[]{0f,0.82f,1f},Positions=new[]{0f,0.6f,1f}};
                    g.FillRectangle(brush,0,0,w,Px(78));
                }
                MainForm.Glyph(g,"loved",MainForm.Lilac,m,Px(23),Px(33));
            }
            else
            {
                using(var brush=new SolidBrush(MainForm.Rail))g.FillRectangle(brush,0,0,rail,h);
                MainForm.Glyph(g,"grid",MainForm.Accent,m,Px(27),Px(22));
                MainForm.Write(g,picking?"Sources":"Gallery",title,MainForm.White,new Rectangle(m+Px(31),Px(18),rail-m-Px(32),Px(38)),false);
                if(!picking && !Onboarding)MainForm.Write(g,"YOUR PLAYLISTS",info,MainForm.Soft,new Rectangle(m,Px(215),rail-m,Px(26)),false);
                if(!Onboarding && !picking && albums.Items.Count==0)
                    MainForm.Write(g,"No playlists yet",info,MainForm.Soft,new Rectangle(m,Px(301),rail-m,Px(26)),false);
            }
            var left=rail+m+(saved?Px(48):0);
            int edge=InFavorites?play.Left:Onboarding?w-m:picking?import.Left:InAlbum?(photos.Count==0?play.Left:addPhotos.Left):import.Left;
            int space=edge-Px(10)-left;
            string heading=InFavorites?"Favorites":Onboarding?"Your playlists":picking?"Add to "+Album.Name:InAlbum?Album.Name:sections[section].Text;
            string count=photos.Count+(photos.Count==1?" photo":" photos");
            MainForm.Write(g,heading,title,MainForm.White,new Rectangle(left,Px(10),space,Px(38)),false);
            string hint=Onboarding?"Group your photos and play them in rotation.":picking?"Select as many photos as you like.":
                count+(InFavorites?"   ·   Newest likes first":InAlbum?"   ·   Playlist":
                section==1?"   ·   Last viewed first":section==2?"   ·   From your files":"   ·   Select a photo to preview or save it.");
            if(!InAlbum || picking)
                MainForm.Write(g,notice!=""?notice:hint,info,notice!=""?MainForm.Accent:MainForm.Soft,new Rectangle(left,Px(46),space,Px(25)),false);
            else
            {
                MainForm.Write(g,hint,info,MainForm.Soft,new Rectangle(left,Px(46),space,Px(24)),false);
                MainForm.Write(g,notice,info,MainForm.Accent,new Rectangle(left,Px(70),rename.Left-left,Px(32)),false);
            }
            if(photos.Count>0 || picking)
                using(var border=new Pen(MainForm.Line))g.DrawLine(border,rail+m,apply.Top-Px(18),w-m,apply.Top-Px(18));
            if(photos.Count==0)
            {
                var empty=Onboarding?"Create your first playlist":picking?"No new photos here":InFavorites?"No favorites yet":
                    InAlbum?"This playlist is empty":section==1?"No recent photos":section==2?"No imported photos":"No photos yet";
                var prompt=Onboarding?"Give it a name, then pick the photos you want to rotate.":
                    picking?"Try another collection or import photos from your PC.":
                    InFavorites?"Select the heart on a photo to keep it here.":
                    InAlbum?"Pick from your gallery or import photos from your PC.":"Browse a theme or import photos from your PC.";
                int middle=grid.Top+grid.Height/2-(Onboarding || (InAlbum && !picking)?Px(32):0);
                MainForm.Glyph(g,InFavorites?"heart":InAlbum || Onboarding?"folder":"view",MainForm.Accent,rail+(w-rail)/2-Px(20),middle-Px(55),Px(40));
                MainForm.Write(g,empty,title,MainForm.White,new Rectangle(rail,middle-Px(10),w-rail,Px(42)),true);
                MainForm.Write(g,prompt,label,MainForm.Soft,new Rectangle(rail,middle+Px(38),w-rail,Px(25)),true);
            }
            if(picking)
            {
                MainForm.Write(g,picked.Count+" selected",label,MainForm.Accent,new Rectangle(rail+m,apply.Top,cancel.Left-rail-m-Px(8),Px(38)),false);
                return;
            }
            int width=preview.Left-rail-m-Px(12);
            var p=Selected;
            if(p==null) return;
            MainForm.Write(g,p.Title??"Untitled",label,MainForm.White,new Rectangle(rail+m,apply.Top-Px(3),width,Px(22)),false);
            string details=Usable(p)?p.Width+" × "+p.Height+(width>=Px(238)?"   ·   "+p.Provider:""):
                InFavorites && width>=Px(270)?"File unavailable. Remove it with the heart.":"File unavailable";
            MainForm.Write(g,details,info,MainForm.Soft,new Rectangle(rail+m,apply.Top+Px(19),width,Px(22)),false);
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && ready)
            {
                ready=false;
                foreach(var image in images.Values) image.Dispose();
                images.Clear();
                tip.Dispose();
            }
            base.Dispose(disposing);
            if(disposing){label.Dispose();title.Dispose();info.Dispose();}
        }
    }
}
