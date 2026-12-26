using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Negar
{
    internal sealed partial class MainForm : NegarWindow
    {
        internal static readonly Color Ink = Color.FromArgb(7, 18, 33), Rail = Color.FromArgb(10, 32, 50),
            PanelColor = Color.FromArgb(18, 44, 66), Line = Color.FromArgb(42, 72, 99),
            Accent = Color.FromArgb(134, 206, 255), Selected = Color.FromArgb(23, 62, 94),
            Highlight = Color.FromArgb(176, 224, 255), Lilac = Color.FromArgb(180, 185, 255),
            White = Color.FromArgb(239, 246, 255), Soft = Color.FromArgb(171, 194, 216);
        Bitmap header;

        readonly Controller c;
        readonly ToolTip tip = new ToolTip { AutoPopDelay = 15000, InitialDelay = 420, ReshowDelay = 100 };
        readonly Timer clock = new Timer { Interval = 1000 };
        readonly Panel nav = new Panel { AutoScroll = true, BackColor = Rail };
        readonly List<Tile> choices = new List<Tile>();
        readonly Label library = new Label { ForeColor = Lilac, Text = "LIBRARY", TextAlign = ContentAlignment.MiddleLeft };
        readonly Tile settings, gallery, previous, next, heart, save, apply, link, period, start, display;
        readonly Label themes = new Label { ForeColor = Lilac, Text = "THEMES", TextAlign = ContentAlignment.MiddleLeft };
        readonly Filmstrip strip;
        bool compact;
        Size previewScreen=Desktop.TargetSize();
        readonly Preview preview;
        readonly Label status;
        readonly Label connection=new Label{Name="Connection",ForeColor=Lilac,BackColor=Rail,UseMnemonic=false,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        readonly Font heading = new Font("Segoe UI Semibold", 15),
            subtitle = new Font("Segoe UI Semibold", 11.5f),
            caps = new Font("Segoe UI Semibold", 8.5f),
            small = new Font("Segoe UI", 9),
            regular = new Font("Segoe UI", 10),
            bold = new Font("Segoe UI Semibold", 10);

        float scale;
        int railWidth, navTop, foot, margin, row, recentCount;
        Rectangle timerBox;
        bool ready;
        int Px(int units) { return (int)Math.Round(units * scale); }

        public MainForm(Controller controller)
        {
            c = controller;
            Text = Brand.Name;
            Icon = c.Icon;
            BackColor = Ink;
            ForeColor = White;
            Font = regular;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            ResizeRedraw = true;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(Px(800), work.Width), Math.Min(Px(495), work.Height));
            Size = new Size(Math.Min(Px(1150), work.Width - Px(28)), Math.Min(Px(810), work.Height - Px(22)));

            // CreateGraphics created the handle before the final DPI-scaled size was known.
            Location = new Point(work.Left + (work.Width-Width)/2, work.Top + (work.Height-Height)/2);
            library.Font = themes.Font = caps;
            nav.Controls.Add(themes);
            Controls.Add(nav);
            nav.Controls.Add(library);
            gallery = Add(nav, "Gallery", "grid", "row", c.Gallery, "Browse photos, favorites, recent picks, imports and playlists");
            settings = Add(this, "Settings", "settings", "row", c.Settings, "Display, timing and startup preferences");
            settings.BackColor = Rail;
            connection.Font=small;
            Controls.Add(connection);
            previous = Add(this, "", "previous", "outline", c.Previous, "Previous photo");
            display = Add(this, "", "", "source", ShowDisplays, "Preview on another screen");
            next = Add(this, "Next photo", "next", "outline", c.Next, "Preview another photo");
            preview = new Preview(this) { BackColor = Ink, TabStop = false };
            Controls.Add(preview);
            strip = new Filmstrip(this);
            Controls.Add(strip);
            link = Add(this, "", "", "source", c.OpenPage, "");
            heart = Add(this, "", "heart", "outline", c.ToggleFavorite, "Save to Favorites");
            save = Add(this, "Add to playlist", "add", "outline", c.AddToPlaylist, "Add to playlist");
            apply = Add(this, "Set wallpaper", "screen", "primary", c.Apply, "Apply this photo once");
            status = new Label { TextAlign = ContentAlignment.MiddleLeft, Font = small, ForeColor = Soft,
                AutoEllipsis = true, UseMnemonic = false, BackColor = Color.Transparent };
            Controls.Add(status);
            period = Add(this, "", "down", "outline", ShowIntervals, "Choose a rotation interval");
            start = Add(this, "", "", "run", c.ToggleRun, "");

            ready = true;
            c.Owner = this;
            c.Changed += Sync;
            Sync();
            clock.Tick += delegate { if (Visible && c.Running) Invalidate(timerBox); };
            clock.Enabled = Visible && c.Running;
        }

        Tile Add(Control parent, string text, string symbol, string style, Action click, string help)
        {
            var tile = new Tile(this) { Text = text, Symbol = symbol, Style = style, BackColor = parent.BackColor,
                Font = style == "row" ? regular : style == "source" ? small : bold,
                AccessibleName = text.Length > 0 ? text : help };
            tile.Click += delegate { click(); };
            tip.SetToolTip(tile, help);
            parent.Controls.Add(tile);
            return tile;
        }

        static readonly string[] symbols = { "compass", "view", "city", "rain", "waves", "moon", "neon", "camera", "heart", "mix" };

        void Sync()
        {
            string[] names = Library.Sidebar;
            if (!choices.Select(b => b.Text).SequenceEqual(names))
            {
                nav.SuspendLayout();
                foreach (Tile button in choices) { tip.SetToolTip(button, null); button.Dispose(); }
                choices.Clear();
                for (int i = 0; i < names.Length; ++i)
                {
                    string name = names[i];
                    Tile b = Add(nav, name, symbols[i], "row",
                        delegate { if (name == "Theme mix") c.Mix(); else c.Select(name); },
                        name == "Theme mix" ? "Choose several themes to rotate together" : name==Library.Moments?"Everyday objects, cars and quiet details":name=="Discover"?"All themes, including Neon and Moments":name);
                    b.TabIndex = NavIndex(i);
                    choices.Add(b);
                }
                gallery.TabIndex = 2;
                nav.ResumeLayout(false);
                Arrange();
            }
            foreach (Tile b in choices)
            {
                bool was = b.Active;
                b.Active = b.Text == c.Selection || (b.Text=="Landscapes" && (c.Selection=="Mountains" || c.Selection=="Forest"));
                b.AccessibleDescription = b.Active ? "Selected" : "";
                b.Enabled = c.CanBrowse;
                b.Invalidate();
                if (b.Active && !was) nav.ScrollControlIntoView(b);
            }
            Photo photo = c.ChangingTheme ? null : c.Current;
            display.Enabled=Screen.AllScreens.Length>1;
            display.Text = display.AccessibleName = previewScreen.Width+" × "+previewScreen.Height+
                (display.Enabled?"   ▾":"");
            settings.Enabled = previous.Enabled = gallery.Enabled = c.CanBrowse;
            period.Enabled = next.Enabled = !c.Busy;
            heart.Enabled = apply.Enabled = save.Enabled = !c.Busy && photo != null;
            heart.Active = photo != null && c.Favorite;
            tip.SetToolTip(heart, heart.AccessibleName = c.Favorite ? "Remove from Favorites" : "Save to Favorites");
            start.Enabled = !c.Busy || c.Running;
            start.Symbol = c.Running ? "pause" : "play";
            start.Text = start.AccessibleName = c.Running ? "Pause" : "Start";
            tip.SetToolTip(start, c.Running ? "Pause automatic changes" : "Set wallpaper now and start automatic changes");
            period.Text = period.AccessibleName = "Every " + Interval(c.Minutes);
            strip.Enabled = !c.Busy;
            string author = photo == null || String.IsNullOrWhiteSpace(photo.Author) ? "" : "   ·   " + photo.Author;
            link.Visible = photo != null;
            link.Enabled = photo != null && !String.IsNullOrEmpty(photo.Page);
            link.Text = link.AccessibleName = photo == null ? "" : photo.Width + " × " + photo.Height +
                "   ·   " + photo.Provider + (link.Enabled ? " ↗" : "") + author;
            tip.SetToolTip(link, photo == null ? "" : photo.Title + Environment.NewLine + link.Text);
            connection.Visible=c.Connection!="";
            connection.Text=c.Connection+"\nUsing saved photos";
            tip.SetToolTip(connection,"No new downloads. You can still browse saved and included pictures.");
            status.Text = c.Status ?? "";
            status.ForeColor = c.Busy ? Accent : Soft;
            tip.SetToolTip(status, status.Text);
            recentCount=c.Recent.Length;
            Arrange();
            var active=choices.Find(b=>b.Active);
            if(active!=null && nav.VerticalScroll.Visible && (active.Top<0 || active.Bottom>nav.ClientSize.Height))
                nav.ScrollControlIntoView(active);
            RefreshPreview();
            Invalidate(true);
        }

        void RefreshPreview()
        {
            if (!ready) return;
            bool shown = Visible && WindowState != FormWindowState.Minimized;
            clock.Enabled = shown && c.Running;
            strip.SetPhotos(shown && strip.Visible ? c.Recent : null);
            c.PreviewSize=previewScreen;
            preview.LoadPhoto(shown && !c.ChangingTheme && c.Current != null ? c.Current.File : null, previewScreen,c.Mode,c.Adjustments);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg==0x007e && ready) // WM_DISPLAYCHANGE
            {
                previewScreen=Desktop.TargetSize();
                Sync();
            }
        }

        void ShowDisplays()
        {
            var menu=new ContextMenuStrip();
            var displays=Desktop.DisplaySizes();
            foreach(var size in displays)
            {
                var screen=size;
                var item=new ToolStripMenuItem("Preview  "+size.Width+" × "+size.Height+
                    (size==displays[0]?"  (primary)":"")){Checked=previewScreen==size};
                item.Click+=delegate{previewScreen=screen;Sync();};
                menu.Items.Add(item);
            }
            menu.Closed+=delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(display,new Point(0,display.Height));
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            RefreshPreview();
        }

        static string Interval(int minutes)
        {
            if (minutes % 1440 == 0) return minutes == 1440 ? "day" : (minutes / 1440) + " days";
            if (minutes % 60 == 0) return minutes == 60 ? "hour" : (minutes / 60) + " hours";
            return minutes == 1 ? "minute" : minutes + " min";
        }

        // Keep library actions at the top even when the theme list needs to scroll.
        static int NavIndex(int index)
        {
            return index == 8 ? 1 : index < 8 ? 4 + index : index + 3;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (ready && WindowState != FormWindowState.Minimized) Arrange();
            RefreshPreview();
        }

        void Arrange()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 1 || h < 1) return;
            bool narrow = w < Px(950);
            compact = h < Px(640);
            railWidth = Px(narrow ? 173 : 196);
            margin = Px(narrow || compact ? 13 : 19);
            int left = railWidth + margin, width = Math.Max(1, w - left - margin);
            int action = Px(compact ? 31 : 36), gap = Px(compact ? 7 : 10);
            navTop = Px(compact ? 64 : 85);
            foot = h - Px(compact ? 47 : 57);
            int notice=c.Connection==""?0:Px(43);
            connection.SetBounds(Px(20),foot-notice,railWidth-Px(24),notice);
            int navHeight = Math.Max(1, foot - navTop - Px(6)-notice);
            row = Math.Min(Px(39), Math.Max(Px(28), navHeight / Math.Min(17,choices.Count+3)));
            nav.SetBounds(0, navTop, railWidth, navHeight);
            Point scroll = nav.AutoScrollPosition;
            nav.SuspendLayout();
            nav.AutoScrollPosition = Point.Empty;
            int scrollBar = (choices.Count + 3) * row > navHeight ? SystemInformation.VerticalScrollBarWidth : 0;
            int itemWidth = railWidth - Px(20) - scrollBar;
            for (int i = 0; i < choices.Count; ++i)
                choices[i].SetBounds(Px(10), NavIndex(i) * row, itemWidth, row - Px(2));
            library.SetBounds(Px(21), 0, itemWidth - Px(20), row);
            gallery.SetBounds(Px(10), 2 * row, itemWidth, row - Px(2));
            themes.SetBounds(Px(21), 3 * row, itemWidth - Px(20), row);
            nav.ResumeLayout(true);
            nav.AutoScrollPosition = new Point(0, -scroll.Y);
            settings.SetBounds(Px(10), foot + (h - foot - action) / 2, railWidth - Px(20), action);

            int headerAction = Px(compact ? 28 : 32);
            next.SetBounds(w - margin - Px(138), Px(compact ? 4 : 6), Px(138), headerAction);
            previous.SetBounds(next.Left - headerAction - Px(8), next.Top, headerAction, headerAction);
            int titleWidth=TextRenderer.MeasureText(c.Heading,heading,Size.Empty,TextFormatFlags.NoPadding).Width;
            int displayLeft=Math.Min(left+titleWidth+Px(16),previous.Left-Px(138));
            display.SetBounds(displayLeft,next.Top+(headerAction-Px(23))/2+Px(1),Math.Max(1,previous.Left-displayLeft-gap),Px(23));
            int footer = Px(compact ? 47 : 60);
            timerBox = new Rectangle(left,h-footer,width,footer);
            int cy = timerBox.Top + (footer - action) / 2;
            start.SetBounds(timerBox.Right - Px(100), cy, Px(100), action);
            period.Visible = true;
            period.SetBounds(start.Left - Px(176), cy, Px(165), action);
            int y = timerBox.Top - Px(compact ? 62 : 69);
            // The heading has more whitespace than its buttons. Balance the
            // rim against both, with extra room above the dense thumbnail row.
            int frost=Px(5);
            int top=next.Bottom+Px(compact ? 6 : 7)+frost;
            int stripHeight=Px(compact ? 32 : 49);
            int stripToInfo=Px(compact ? 6 : 8);
            bool showStrip = h >= Px(530) && recentCount>1;
            strip.Visible=showStrip;
            int below=frost+Px(showStrip ? (compact ? 9 : 12) : (compact ? 6 : 8));
            int maxHeight=Math.Max(1,y-(showStrip?stripToInfo+stripHeight:0)-below-top);
            double fit=Math.Min(width/(double)previewScreen.Width,maxHeight/(double)previewScreen.Height);
            int frameWidth=Math.Max(1,(int)Math.Round(previewScreen.Width*fit));
            int frameHeight=Math.Max(1,(int)Math.Round(previewScreen.Height*fit));
            int excess=Math.Max(0,maxHeight-frameHeight);
            // Tighten the photo and information into one group even with no recent strip.
            int space=Math.Min(Px(12),excess/4);
            top+=space;
            y-=excess-space*2;
            apply.SetBounds(w - margin - Px(166), y, Px(166), action);
            save.Symbol=width>=Px(690)?"add":"";
            int saveWidth=Px(save.Symbol.Length==0?123:158);
            save.SetBounds(apply.Left - Px(9) - saveWidth, y, saveWidth, action);
            heart.SetBounds(save.Left - Px(8) - action, y, action, action);
            link.SetBounds(left, y + Px(20), Math.Max(1, heart.Left - left - Px(12)), Px(24));
            status.SetBounds(left - Px(2), y + Px(42), width, Px(19));
            strip.SetBounds(left, y - stripToInfo - stripHeight, width, stripHeight);
            preview.SetBounds(left+(width-frameWidth)/2-frost,top-frost,
                frameWidth+2*frost,frameHeight+2*frost);
            Invalidate(true);
        }

        // Keep the content area neutral. The preview has its own narrow glass rim.
        void Surface(Graphics g, Point origin, Size size)
        {
            var state = g.Save();
            g.SetClip(new Rectangle(Point.Empty, size), CombineMode.Intersect);
            using (var ink = new SolidBrush(Ink)) g.FillRectangle(ink, 0, 0, size.Width, size.Height);
            g.Restore(state);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Surface(e.Graphics, Point.Empty, ClientSize);
        }

        internal static void Write(Graphics g, string text, Font font, Color color, Rectangle rect, bool centered)
        {
            if (rect.Width < 1 || rect.Height < 1) return;
            TextRenderer.DrawText(g, text ?? "", font, rect, color, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis |
                (centered ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }

        internal static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        internal static void Box(Graphics g, Rectangle r, int radius, Color fill, Color outline)
        {
            using (var p = Round(r, radius))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(outline))
            {
                g.FillPath(b, p);
                if (outline.A != 0) g.DrawPath(pen, p);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!ready) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int left = railWidth + margin;
            using (var b = new SolidBrush(Rail)) g.FillRectangle(b, 0, 0, railWidth, ClientSize.Height);
            using (var pen = new Pen(Line)) g.DrawLine(pen, Px(18), foot, railWidth - Px(18), foot);
            if(header==null || header.Width!=railWidth || header.Height!=navTop)
            {
                if(header!=null)header.Dispose();
                header=Brand.Header(railWidth,navTop);
            }
            g.DrawImageUnscaled(header,0,0);
            Write(g, c.Heading, heading, White, new Rectangle(left, 0,
                display.Left - left - Px(9), next.Top*2+next.Height), false);
            Write(g, c.ChangingTheme ? "Finding a photo…" : c.Current == null ? "Photo preview" : c.Current.Title, subtitle, White,
                new Rectangle(left, apply.Top - Px(4), link.Width, Px(25)), false);

            using (var divider = new Pen(Color.FromArgb(45, White)))
                g.DrawLine(divider,timerBox.Left,timerBox.Top,timerBox.Right,timerBox.Top);
            int mid = timerBox.Top + timerBox.Height / 2;
            bool showIcon = timerBox.Width > Px(450);
            if (showIcon) Glyph(g, "clock", c.Running ? Accent : Soft, timerBox.Left, mid - Px(12), Px(24));
            int x = timerBox.Left + Px(showIcon ? 36 : 0);
            int timerRight = period.Visible ? period.Left : start.Left;
            var remaining = c.Due - DateTime.Now;
            string detail = c.Running ? (remaining.TotalSeconds <= 0 ? "Changing soon" :
                "Next in " + (remaining.TotalHours >= 1 ? ((int)remaining.TotalHours) + "h " + remaining.Minutes + "m" :
                remaining.Minutes + "m " + remaining.Seconds + "s")) : period.Visible ? "Paused" : "Paused   ·   Every " + Interval(c.Minutes);
            Write(g, "Auto-change", bold, White, new Rectangle(x, mid - Px(22), timerRight - x - Px(5), Px(23)), false);
            Write(g, detail, small, c.Running ? Accent : Soft, new Rectangle(x, mid, timerRight - x - Px(5), Px(22)), false);
        }

        // The same small vector set is used on the sidebar and the action controls.
        internal static void Glyph(Graphics g, string symbol, Color color, int x, int y, int size)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 24f, size / 24f);
            using (var p = new Pen(color, 1.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var b = new SolidBrush(color))
            {
                Action<int[]> line = delegate(int[] coords)
                {
                    Point[] points = new Point[coords.Length / 2];
                    for (int i = 0; i < points.Length; i++) points[i] = new Point(coords[i * 2], coords[i * 2 + 1]);
                    g.DrawLines(p, points);
                };
                switch (symbol)
                {
                    case "compass":
                        g.DrawEllipse(p, 2, 2, 20, 20);
                        line(new[] { 17, 7, 14, 14, 7, 17, 10, 10, 17, 7 }); break;
                    case "view":
                        g.DrawRectangle(p, 2, 4, 20, 16);
                        g.DrawEllipse(p, 6, 7, 3, 3);
                        line(new[] { 3, 18, 8, 13, 11, 16, 16, 10, 21, 16 }); break;
                    case "city":
                        line(new[] { 2, 21, 22, 21, 20, 21, 20, 10, 13, 10, 13, 3, 4, 3, 4, 21 });
                        g.DrawLine(p, 13, 10, 13, 21);
                        for (int j = 7; j < 19; j += 5) g.DrawLine(p, 8, j, 9, j);
                        break;
                    case "rain":
                        g.DrawBezier(p, 6, 14, -1, 14, 1, 5, 6, 6);
                        g.DrawBezier(p, 6, 6, 8, 0, 17, 2, 17, 8);
                        g.DrawBezier(p, 17, 8, 23, 6, 24, 14, 18, 14);
                        for (int j = 8; j < 20; j += 5) g.DrawLine(p, j, 17, j - 2, 21);
                        break;
                    case "waves":
                        for (int j = 6; j <= 18; j += 6)
                            g.DrawBezier(p, 2, j, 10, j - 6, 14, j + 6, 22, j);
                        break;
                    case "mountain":
                        line(new[] { 2, 20, 10, 4, 18, 20, 2, 20, 22, 20, 17, 10, 15, 13 });
                        line(new[] { 7, 11, 10, 13, 13, 11 }); break;
                    case "tree":
                        line(new[] { 12, 2, 5, 11, 8, 11, 3, 18, 21, 18, 16, 11, 19, 11, 12, 2 });
                        g.DrawLine(p, 12, 18, 12, 22); break;
                    case "camera":
                        line(new[]{2,7,7,7,9,4,15,4,17,7,22,7,22,20,2,20,2,7});
                        g.DrawEllipse(p,8,9,8,8);
                        break;
                    case "neon":
                        line(new[]{2,18,8,7,12,14,15,10,22,18,2,18});
                        line(new[]{14,6,16,2,18,6,16,8,14,6}); break;
                    case "moon":
                        g.DrawBezier(p, 11, 2, -4, 5, 4, 30, 21, 17);
                        g.DrawBezier(p, 21, 17, 13, 18, 7, 10, 11, 2); break;
                    case "heart":
                    case "loved":
                        using (var path = new GraphicsPath())
                        {
                            path.AddBezier(12, 21, -8, 9, 6, -2, 12, 7);
                            path.AddBezier(12, 7, 18, -2, 32, 9, 12, 21);
                            if (symbol == "loved") g.FillPath(b, path);
                            g.DrawPath(p, path);
                        }
                        break;
                    case "folder":
                        line(new[] { 2, 5, 9, 5, 12, 8, 22, 8, 22, 20, 2, 20, 2, 5 });
                        g.DrawLine(p, 2, 11, 22, 11); break;
                    case "list":
                    case "add":
                        g.DrawLine(p, 3, 6, 19, 6);
                        g.DrawLine(p, 3, 12, 12, 12);
                        g.DrawLine(p, 3, 18, 10, 18);
                        if (symbol == "add") { g.DrawLine(p, 18, 13, 18, 21); g.DrawLine(p, 14, 17, 22, 17); }
                        break;
                    case "screen":
                        g.DrawRectangle(p, 2, 4, 20, 13); g.DrawLine(p, 12, 17, 12, 21); g.DrawLine(p, 8, 21, 16, 21); break;
                    case "next":
                        g.DrawLine(p, 3, 12, 20, 12);
                        line(new[] { 13, 5, 20, 12, 13, 19 }); break;
                    case "previous":
                        g.DrawLine(p, 4, 12, 21, 12);
                        line(new[] { 11, 5, 4, 12, 11, 19 }); break;
                    case "grid":
                        for (int j = 3; j < 20; j += 10)
                            for (int k = 3; k < 20; k += 10) g.DrawRectangle(p, j, k, 7, 7);
                        break;
                    case "mix":
                        line(new[] { 3, 6, 7, 6, 16, 18, 21, 18 });
                        line(new[] { 3, 18, 7, 18, 16, 6, 21, 6 });
                        line(new[] { 18, 3, 21, 6, 18, 9 });
                        line(new[] { 18, 15, 21, 18, 18, 21 }); break;
                    case "settings":
                        for(int i=0;i<8;i++)
                        {
                            g.DrawLine(p,12,2,12,5);
                            g.TranslateTransform(12,12);
                            g.RotateTransform(45);
                            g.TranslateTransform(-12,-12);
                        }
                        g.DrawEllipse(p,4,4,16,16);
                        g.DrawEllipse(p,9,9,6,6); break;
                    case "clock":
                        g.DrawEllipse(p, 2, 2, 20, 20); line(new[] { 12, 6, 12, 12, 16, 15 }); break;
                    case "play":
                        g.FillPolygon(b, new[] { new Point(6, 3), new Point(21, 12), new Point(6, 21) }); break;
                    case "pause":
                        g.FillRectangle(b, 5, 4, 5, 16); g.FillRectangle(b, 14, 4, 5, 16); break;
                    case "down":
                        line(new[] { 5, 9, 12, 16, 19, 9 }); break;
                }
            }
            g.Restore(state);
        }

        sealed class Tile : Button
        {
            readonly MainForm form;
            public string Style, Symbol;
            public bool Active;
            bool hover, pressed;
            public Tile(MainForm owner)
            {
                form = owner;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                UseMnemonic = false;
                Cursor = Cursors.Hand;
                DoubleBuffered = true;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; pressed = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                if (Parent == form && Style != "row") form.Surface(g, Location, Size);
                else if (Parent is Filmstrip) form.Surface(g,new Point(Parent.Left+Left,Parent.Top+Top),Size);
                else g.Clear(BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool hot = Enabled && hover;
                Color bg = hot ? Line : BackColor, fg = White, border = Color.Transparent;
                bool side = Style == "row";
                if (Style == "outline")
                {
                    border = hot ? Soft : Color.FromArgb(52,White);
                    bg = hot ? Line : PanelColor;
                }
                if (Style == "primary") { bg = hot ? Highlight : Accent; fg = Ink; }
                if (Style == "run" || (side && Active)) { bg = hot ? Color.FromArgb(32, 78, 115) : Selected; fg = Accent; }
                if (!Enabled) { fg = Soft; if (!side) bg = PanelColor; }
                if (Style == "source") { bg = BackColor; fg = hot ? Accent : Soft; }
                if (pressed && hot) bg = ControlPaint.Dark(bg, 0.1f);
                if (Focused && ShowFocusCues) border = Lilac;
                var r = new Rectangle(1, 1, Width - 3, Height - 3);
                if (r.Width < 2 || r.Height < 2) return;
                if (bg != BackColor || border.A != 0) Box(g, r, form.Px(9), bg, border);
                int ix = form.Px(11), d = form.Px(19), gap = form.Px(9), cy = (Height - d) / 2;
                if (Style == "source") Write(g, Text, Font, fg, ClientRectangle, false);
                else if (side)
                {
                    Glyph(g, Symbol, Active ? Accent : Soft, ix, cy, d);
                    int x = ix + d + form.Px(12);
                    Write(g, Text, Active ? form.bold : Font, fg, new Rectangle(x, 0, Width - x - gap, Height), false);
                }
                else if (Text.Length == 0)
                    Glyph(g, Active ? "loved" : Symbol, Active ? Lilac : fg, (Width - d) / 2, cy, d);
                else if (Symbol.Length == 0) Write(g, Text, Font, fg, ClientRectangle, true);
                else
                {
                    bool trailing = Symbol == "down" || Symbol == "next";
                    int textWidth = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                    int x = Math.Max(gap, (Width - d - gap - textWidth) / 2);
                    Glyph(g, Symbol, fg, trailing ? Width - x - d : x, cy, d);
                    Write(g, Text, Font, fg, new Rectangle(trailing ? x : x + d + gap, 0, Width - 2 * x - d - gap, Height), true);
                }
            }
        }

        // Recent photos are read locally. Keep only the visible strip in memory,
        // with at most one thumbnail decode in flight even during rapid navigation.
        sealed class Filmstrip : Control
        {
            readonly MainForm form;
            readonly List<Button> slots = new List<Button>();
            readonly Dictionary<string,Bitmap> images = new Dictionary<string,Bitmap>();
            readonly Button open;
            Photo[] photos = new Photo[0];
            bool loading;
            int count;

            public Filmstrip(MainForm owner)
            {
                form=owner;
                DoubleBuffered=ResizeRedraw=true;
                TabStop=false;
                AccessibleName="Recent photos";
                open=form.Add(this,"Recent","grid","outline",form.c.ShowRecent,"Open all recent photos");
                for(int i=0;i<8;i++)
                {
                    int n=i;
                    var item=new Button{Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,
                        BackColor=PanelColor,TabStop=true,Visible=false};
                    item.FlatAppearance.BorderSize=0;
                    item.Paint+=delegate(object sender,PaintEventArgs e){PaintPhoto(e.Graphics,item,n);};
                    item.Click+=delegate {if(n<count) form.c.Preview(photos[n]);};
                    item.MouseEnter+=delegate{item.Invalidate();};
                    item.MouseLeave+=delegate{item.Invalidate();};
                    slots.Add(item);
                    Controls.Add(item);
                }
            }

            public void SetPhotos(Photo[] recent)
            {
                photos=(recent??new Photo[0]).Where(p=>p!=null && !string.IsNullOrEmpty(p.File))
                    .GroupBy(p=>p.File).Select(g=>g.First()).Take(slots.Count).ToArray();
                LayoutItems();
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                if(open!=null) LayoutItems();
            }

            void LayoutItems()
            {
                int gap=form.Px(7), buttonWidth=form.Px(109), h=Math.Min(form.Px(40),Height);
                open.SetBounds(Width-buttonWidth,(Height-h)/2,buttonWidth,h);
                int left=0, width=Math.Max(1,open.Left-form.Px(12));
                count=Math.Min(photos.Length,Math.Max(0,width/(gap+form.Px(68))));
                int slotWidth=Math.Min(Height*16/9,(width+gap)/Math.Max(1,count)-gap);
                for(int i=0;i<slots.Count;i++)
                {
                    var item=slots[i];
                    item.Visible=i<count;
                    if(i>=count) continue;
                    int itemHeight=Math.Min(Height,slotWidth*10/16);
                    item.SetBounds(left,(Height-itemHeight)/2,slotWidth,itemHeight);
                    item.AccessibleName="Preview "+photos[i].Title;
                    form.tip.SetToolTip(item,photos[i].Title);
                    left+=slotWidth+gap;
                }
                var keep=photos.Take(count).Select(p=>p.File).ToArray();
                foreach(string path in images.Keys.Except(keep).ToList())
                {
                    if(images[path]!=null) images[path].Dispose();
                    images.Remove(path);
                }
                Invalidate(true);
                if(!loading && count>0) LoadStrip();
            }

            async void LoadStrip()
            {
                loading=true;
                try
                {
                    while(!IsDisposed)
                    {
                        var next=photos.Take(count).FirstOrDefault(p=>!images.ContainsKey(p.File));
                        if(next==null) return;
                        var path=next.File;
                        Bitmap small=null;
                        try {small=await Task.Run(()=>PreviewCache.Thumbnail(path));}
                        catch(Exception ex)
                        {
                            if(!(ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OutOfMemoryException ||
                                ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.ExternalException)) throw;
                            // Keep an explicit unavailable tile, with selection and history intact.
                        }
                        if(IsDisposed || !photos.Take(count).Any(p=>p.File==path))
                        {
                            if(small!=null) small.Dispose();
                            continue;
                        }
                        images[path]=small;
                        Invalidate(true);
                    }
                }
                finally{loading=false;}
            }

            void PaintPhoto(Graphics g,Button item,int n)
            {
                if(n>=count || item.Width<3 || item.Height<3) return;
                form.Surface(g,new Point(Left+item.Left,Top+item.Top),item.Size);
                var p=photos[n];
                bool selected=form.c.Current!=null && form.c.Current.Key==p.Key;
                bool hot=item.Focused || item.ClientRectangle.Contains(item.PointToClient(Cursor.Position));
                var bounds=new Rectangle(1,1,item.Width-3,item.Height-3);
                using(var path=Round(bounds,form.Px(7)))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    var state=g.Save();
                    g.SetClip(path);
                    Bitmap img;
                    bool available=images.TryGetValue(p.File,out img);
                    if(img!=null)
                    {
                        var crop=Desktop.CenterCrop(img.Size,bounds.Size);
                        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                        g.DrawImage(img,bounds,crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel);
                        if(!selected && !hot)
                            using(var shade=new SolidBrush(Color.FromArgb(65,Ink))) g.FillRectangle(shade,bounds);
                    }
                    else
                    {
                        using(var brush=new SolidBrush(PanelColor)) g.FillRectangle(brush,bounds);
                        Write(g,available?"Missing":"…",form.small,Soft,bounds,true);
                    }
                    g.Restore(state);
                    using(var pen=new Pen(selected?Accent:hot?White:Color.FromArgb(65,White),selected?2:1))
                        g.DrawPath(pen,path);
                }
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if(form!=null) form.Surface(e.Graphics,Location,Size);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                int x=count==0?0:slots[count-1].Right+form.Px(15);
                if(open.Left-x>=form.Px(196)) Write(e.Graphics,count==0?"Your recent photos appear here":"Recently viewed",
                    form.small,Soft,new Rectangle(x,0,open.Left-x,Height),false);
            }
            protected override void Dispose(bool disposing)
            {
                if(disposing)
                {
                    foreach(var b in images.Values) if(b!=null)b.Dispose();
                    images.Clear();
                }
                base.Dispose(disposing);
            }
        }

        // Cache by source, display and framing. A layout change must refresh the same file.
        sealed class Preview : Control
        {
            readonly MainForm form;
            Bitmap photo;
            Bitmap glow;

            // Limit the blur to a five-unit rim. Keep every interior photo pixel sharp.
            void DrawRim(Graphics g,Rectangle frame)
            {
                if(glow==null)return;
                int margin=form.Px(5);
                var state=g.Save();
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                var r=Rectangle.Inflate(frame,margin,margin);
                int radius=form.Px(8);
                using(var path=Round(r,radius+margin))
                {
                    g.SetClip(path);
                    g.DrawImage(glow,r,1,1,glow.Width-2,glow.Height-2,GraphicsUnit.Pixel);
                }
                g.Restore(state);
                // The outermost edge fades to the page color.
                for(int pad=margin;pad>0;--pad)
                {
                    var edge=Rectangle.Inflate(frame,pad,pad);
                    using(var path=Round(edge,radius+pad))
                    using(var pen=new Pen(Color.FromArgb(85+160*pad/margin,Ink),1.25f))
                        g.DrawPath(pen,path);
                }
            }

            string wanted;
            Size target;
            Framing mode;
            Adjustments adjustments;
            bool loading;
            public Preview(MainForm owner)
            {
                form = owner;
                DoubleBuffered = true;
                ResizeRedraw = true;
                AccessibleName = "Wallpaper preview";
            }

            public async void LoadPhoto(string path, Size display, Framing layout, Adjustments colors)
            {
                if (wanted == path && target==display && mode==layout && adjustments.Equals(colors)) return;
                adjustments=colors;
                wanted = path;
                target=display;
                mode=layout;
                ResetImages();
                Invalidate();
                if (loading) return;
                loading = true;
                try
                {
                    while (wanted != null && !IsDisposed)
                    {
                        string current = wanted;
                        var screen=target;
                        var framing=mode;
                        var settings=adjustments;
                        Bitmap small = null,tint=null;
                        try
                        {
                            await Task.Run(delegate
                            {
                                small=PreviewCache.Frame(current,screen,framing,settings);
                                tint=new Bitmap(small,36,22);
                            });
                            if (!IsDisposed && current == wanted && screen==target && framing==mode && adjustments.Equals(settings))
                            {
                                photo = small;
                                glow=tint;
                                tint=null;
                                form.Invalidate(true);
                                small = null;
                            }
                        }
                        catch (Exception ex)
                        {
                            if(!(ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is OutOfMemoryException ||
                                 ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.ExternalException)) throw;
                            // OnPaint shows an unavailable state if this file can no longer be decoded.
                        }
                        finally
                        {
                            if (small != null) small.Dispose();
                            if (tint != null) tint.Dispose();
                        }
                        if (current == wanted && screen==target && framing==mode && adjustments.Equals(settings)) break;
                    }
                }
                finally { loading = false; if (!IsDisposed) Invalidate(); }
            }

            void ResetImages()
            {
                if (photo != null) photo.Dispose();
                if (glow != null) glow.Dispose();
                glow=null;
                if(!form.IsDisposed && !form.Disposing) form.Invalidate(true);
                photo = null;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) ResetImages();
                base.Dispose(disposing);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var state = g.Save();
                if(Width<3 || Height<3) return;
                form.Surface(g,Location,Size);
                if (photo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    int padding=form.Px(5)*2;
                    double fit = Math.Min(1.0, Math.Min((double)(Width-padding) / photo.Width, (double)(Height-padding) / photo.Height));
                    int w = Math.Max(1, (int)Math.Round(photo.Width * fit)), h = Math.Max(1, (int)Math.Round(photo.Height * fit));
                    var frame=new Rectangle((Width-w)/2,(Height-h)/2,w,h);
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    if(frame.Width>form.Px(20)&&frame.Height>form.Px(20)) DrawRim(g,frame);
                    using(var clip=Round(frame,form.Px(8)))
                    using(var edges=new ImageAttributes())
                    {
                        g.SetClip(clip);
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(photo,frame,0,0,photo.Width,photo.Height,GraphicsUnit.Pixel,edges);
                    }
                    g.Restore(state);
                    return;
                }
                else
                {
                    using (var b = new LinearGradientBrush(ClientRectangle, Selected, PanelColor, 40f)) g.FillRectangle(b, ClientRectangle);
                    int d = form.Px(44);
                    Glyph(g, "view", Accent, (Width - d) / 2, Height / 2 - d, d);
                    string message = form.c.ChangingTheme ? "Finding a photo…" : loading || form.c.Busy ? "Loading photo…" : wanted != null ? "Preview unavailable" : "Choose a theme or import photos in Gallery";
                    Write(g, message, form.regular, White, new Rectangle(0, Height / 2, Width, form.Px(50)), true);
                }
                g.Restore(state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ready = false;
                if (c != null)
                {
                    c.Changed -= Sync;
                    if(c.Owner==this) c.Owner=null;
                }
                clock.Dispose();
                tip.Dispose();
            }
            base.Dispose(disposing);
            if (disposing)
            {
                if(header!=null)header.Dispose();
                heading.Dispose(); subtitle.Dispose(); caps.Dispose();
                small.Dispose(); regular.Dispose(); bold.Dispose();
            }
        }
    }
}
