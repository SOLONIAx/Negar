using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

namespace Negar
{
    internal static partial class Tests
    {
        static int passed;
        internal static void Check(bool success,string label)
        {
            if(!success) throw new Exception(label);
            Console.WriteLine("OK  "+label);
            passed++;
        }
        static void Wait(Func<bool> done,int timeout=15000)
        {
            var sw=Stopwatch.StartNew();
            do
            {
                if(sw.ElapsedMilliseconds>timeout) throw new TimeoutException();
                Application.DoEvents();
                Thread.Sleep(15);
            } while(!done());
        }
        static void Render(Form form,string name)
        {
            form.ShowInTaskbar=false;
            form.Opacity=0;
            form.Show();
            var sw=Stopwatch.StartNew();
            Wait(()=>sw.ElapsedMilliseconds>1200);
            using(var bitmap=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                bitmap.Save("bin/"+name+".png",ImageFormat.Png);
            }
            form.Hide();
            Check(form.Controls.Count>0,"GUI rendered "+name);
        }
        static Photo Sample(Library lib,int index)
        {
            using(var b=new Bitmap(320,180))
            using(var stream=new MemoryStream())
            {
                b.SetResolution(300,300);
                using(var g=Graphics.FromImage(b)) g.Clear(Color.FromArgb(240,15*index,30));
                b.Save(stream,ImageFormat.Jpeg);
                var p=Photos.Store(stream.ToArray(),new Photo{Title="Test "+index,Provider="Local photo"},lib.Images);
                lib.Photos.Add(p);
                return p;
            }
        }
        static void ValidateImages(Library lib)
        {
            foreach(var bad in new[]{new byte[16],new byte[50],new byte[24*1024*1024+1]})
            {
                bool rejected=false;
                try {Photos.Inspect(bad);} catch(InvalidDataException){rejected=true;}
                Check(rejected,"Reject invalid image ("+bad.Length+" bytes)");
            }
            var p=Sample(lib,0);
            byte[] jpeg=File.ReadAllBytes(p.File);
            // A minimal EXIF IFD with orientation 6 rotates the image 90 degrees.
            byte[] exif={255,225,0,34,69,120,105,102,0,0,73,73,42,0,8,0,0,0,1,0,
                         18,1,3,0,1,0,0,0,6,0,0,0,0,0,0,0};
            var rotated=Photos.Store(jpeg.Take(2).Concat(exif).Concat(jpeg.Skip(2)).ToArray(),new Photo(),lib.Images);
            using(var pixels=new Bitmap(rotated.File))
                Check(pixels.Size==new Size(180,320) && rotated.Width==180 && rotated.Height==320 &&
                    !Desktop.Qualifies(pixels.Size,new Size(320,180)),"EXIF applied before native-size validation");
            using(var b=new Bitmap(p.File))
            {
                Check(b.GetPixel(319,179).R>210,"300 DPI uses full pixel dimensions");
                foreach(var sz in new[]{new Size(160,90),new Size(90,160),new Size(300,100)})
                using(var canvas=Desktop.Compose(b,sz.Width,sz.Height,Framing.Fit))
                {
                    bool wide=sz.Width*9>sz.Height*16;
                    Check(canvas.GetPixel(sz.Width/2,sz.Height/2).R>210 &&
                        (sz.Width*9==sz.Height*16 || canvas.GetPixel(wide?0:sz.Width/2,wide?sz.Height/2:0).R<200),
                        "Fit and dim margins "+sz);
                }
            }
            var target=new Size(1920,1080);
            var uhd=new Size(3840,2160);
            using(var src=new Bitmap(1920,1080))
            {
                bool rejected=false;
                try {using(var ignored=Desktop.Compose(src,3840,2160)){}}
                catch(InvalidDataException){rejected=true;}
                Check(rejected && !Desktop.Qualifies(target,uhd),"1080p cannot be enlarged onto 4K");
            }
            Check(!Desktop.Qualifies(new Size(4000,2159),uhd) && !Desktop.Qualifies(new Size(3839,4000),uhd)
                && Desktop.Qualifies(uhd,uhd),"Both axes must meet the native minimum");
            Check(Controller.Score(new Photo{Width=3840,Height=2160},target)>
                Controller.Score(new Photo{Width=2160,Height=3840},target),"Rank by aspect ratio");
            Check(Controller.Score(new Photo{Width=1920,Height=1080},target)>
                Controller.Score(new Photo{Width=6000,Height=4000},target),"Prefer native shape to a larger, more heavily trimmed frame");
            Check(Desktop.CenterCrop(new Size(2400,1600),target)==new RectangleF(0,125,2400,1350),
                "A narrower photo loses exactly 125 pixels from top and bottom");
            Check(Desktop.CenterCrop(new Size(2560,1080),target)==new RectangleF(320,0,1920,1080),
                "An ultrawide photo loses exactly 320 pixels from each side");
            foreach(var native in new[]{new Size(2400,1600),new Size(2560,1080),new Size(1920,1280),
                new Size(3840,2160),new Size(2048,3072)})
            using(var src=new Bitmap(native.Width,native.Height))
            {
                var display=native.Height==3072 ? new Size(1080,1920) : target;
                var crop=Desktop.CenterCrop(native,display);
                using(var g=Graphics.FromImage(src))
                {
                    g.Clear(Color.Lime);
                    g.FillRectangle(Brushes.Red,crop.X+crop.Width/2-12,0,24,native.Height);
                    g.FillRectangle(Brushes.Red,0,crop.Y+crop.Height/2-12,native.Width,24);
                    if(crop.Y>5) g.FillRectangle(Brushes.Blue,0,0,native.Width,crop.Y-4);
                    if(crop.X>5) g.FillRectangle(Brushes.Blue,0,0,crop.X-4,native.Height);
                }
                string path=Path.Combine(lib.Root,"test-"+native.Width+"x"+native.Height+".bmp");
                Desktop.Save(src,display,path,Framing.Fill);
                using(var wall=new Bitmap(path))
                using(var preview=Desktop.Preview(src,display,Framing.Fill))
                {
                    int w=display.Width,h=display.Height;
                    bool edges=wall.Size==display && preview.Size==display;
                    for(int i=0;i<w;i++)
                        foreach(int j in new[]{0,h-1})
                            edges &= Bright(wall.GetPixel(i,j)) && wall.GetPixel(i,j)==preview.GetPixel(i,j);
                    for(int j=0;j<h;j++)
                        foreach(int i in new[]{0,w-1})
                            edges &= Bright(wall.GetPixel(i,j)) && wall.GetPixel(i,j)==preview.GetPixel(i,j);
                    Check(edges && wall.GetPixel(w/2,h/2).R>245 && wall.GetPixel(0,0).G>245,
                        "BMP and preview match at every edge with no faded bars "+native+" -> "+display);
                }
            }
        }

        static bool Bright(Color pixel) {return pixel.R+pixel.G>=245 && pixel.B<10;}

        static void Providers(bool live,Library lib)
        {
            using(var s=new Sources(!live))
            {
                bool rejected=false;
                try{s.DownloadAsync(new Photo{Url="https://invalid.example/photo.jpg"},CancellationToken.None).GetAwaiter().GetResult();}
                catch(InvalidDataException){rejected=true;}
                Check(rejected && !Sources.IsTrustedPage("https://wallhaven.cc.example/w/abc123") &&
                    !Sources.IsTrustedPage("http://wallhaven.cc/w/abc123"),"Allow only approved HTTPS origins");
                foreach(var name in Library.Themes)
                {
                    Check(!string.IsNullOrEmpty(s.Keyword(name)),name+" has a live subject query");
                    var all=s.SearchAsync(name,1920,1080,CancellationToken.None).GetAwaiter().GetResult();
                    Check(all.Count>0 && all.All(p=>p.Width>=1920 && p.Height>=1080 && Sources.IsTrustedPage(p.Page) && (p.Theme==name || name=="Discover")),
                        name+" catalog and credits ("+all.Count+")");
                    if(!live)
                    {
                        var high=s.SearchAsync(name,3840,2160,CancellationToken.None).GetAwaiter().GetResult();
                        if(name==Library.Moments)Check(high.Count>14 && high.Any(x=>x.Provider=="NASA") && high.Any(x=>x.Provider=="Wikimedia Commons"),"Online Moments expands the offline collection from multiple providers");
                        Check(high.Count>0 && high.All(p=>p.Width>=3840 && p.Height>=2160),name+" 4K native matches ("+high.Count+")");
                    }
                    if(live && name=="Discover")
                    {
                        foreach(var provider in new[]{"NASA","Wikimedia Commons","Wallhaven"})
                        {
                            bool ok=false;
                            foreach(var photo in all.Where(p=>p.Provider==provider).OrderBy(p=>p.Url.Contains("thumb.wikimedia.org")?0:1).ThenBy(p=>Math.Abs(p.Width-3840)).Take(5))
                            {
                                try
                                {
                                    var bytes=s.DownloadAsync(photo,CancellationToken.None).GetAwaiter().GetResult();
                                    var p=Photos.Store(bytes,photo,lib.Images);
                                    Console.WriteLine(provider+" "+p.Width+"x"+p.Height);
                                    ok=true;break;
                                }
                                catch(Exception ex){Console.WriteLine(ex.Message);}
                            }
                            Check(ok,provider+" live download, validation and normalization");
                        }
                    }
                }
            }
        }

        static void Discovery(Library lib)
        {
            var screens=new[]{new Size(1920,1080)};
            using(var sample=new Bitmap(320,180))
            {
                using(var g=Graphics.FromImage(sample))g.Clear(Color.MidnightBlue);
                var quiet=PhotoReview.Analyze(sample,screens,Framing.Fill);
                for(int y=0;y<180;y++)for(int x=0;x<80;x++)
                    if((x/4+y/4)%2==0)sample.SetPixel(x,y,Color.White);
                var left=PhotoReview.Analyze(sample,screens,Framing.Fill);
                sample.RotateFlip(RotateFlipType.RotateNoneFlipX);
                var right=PhotoReview.Analyze(sample,screens,Framing.Fill);
                Check(quiet.Quiet>right.Quiet && right.Quiet>left.Quiet+0.2,"Automatic ranking penalizes clutter most behind left icons");
                using(var g=Graphics.FromImage(sample))g.Clear(Color.White);
                var daylight=PhotoReview.Analyze(sample,screens,Framing.Fill);
                Check(!daylight.Night && quiet.Night && quiet.Quiet>daylight.Quiet,"Bright photos score lower for white labels and fail Night");
            }
            Check(!Sources.AcceptTags("Night",new HashSet<string>{"photography","night","sunset"}) &&
                !Sources.AcceptTags("Rain",new HashSet<string>{"photography","lightning"}) &&
                Sources.AcceptTags("Night",new HashSet<string>{"night","photography"}),"Verify tags beyond search keywords");
            Check(Sources.AcceptTags("Moments",new HashSet<string>{"photography","camera"}) &&
                Sources.AcceptTags("Moments",new HashSet<string>{"photography","coffee"}) &&
                !Sources.AcceptTags("Moments",new HashSet<string>{"photography","car","people"}) &&
                !Sources.AcceptTags("Moments",new HashSet<string>{"photography","analog photography"}) &&
                !Sources.AcceptTags("Moments",new HashSet<string>{"photography","cityscape","bicycle"}),
                "Moments requires an everyday subject and rejects unrelated or people-focused results");
            var stale=new Photo{Id="wm-73268054",Theme="Night"};
            Check(!Sources.Matches(stale,"Night") && Sources.Matches(stale,"City") &&
                !Sources.Matches(new Photo{Theme="Night",Provider="Wallhaven",Id="wh-123456"},"Night"),
                "Reclassify mislabeled cached scenes and exclude unverified tags");
            int writes=0;
            lib.LocalOnly=true;
            using(var c=new Controller(lib,(a,b,m,colors)=>writes++,true,()=>screens[0]))
            {
                c.Initialize(); Wait(()=>!c.Busy);
                var sunset=c.Current;
                c.Select("Night");Wait(()=>!c.Busy);
                Check(c.Current!=null && c.Current.Id=="starter-night" && c.Current.Width==6000 && c.Heading=="Night",
                    "Offline Night uses the full-resolution Iceland aurora");
                c.Select("Rain");Wait(()=>!c.Busy);
                Check(c.Current!=null && c.Current.Theme=="Rain" && writes==0,"Relevant Rain is available offline at 1080p");
                c.Select("City");Wait(()=>!c.Busy);
                screens[0]=new Size(3840,2160);
                c.Select("Rain");Wait(()=>!c.Busy);
                Check(c.Current==null && c.Status.Contains("unchanged") && writes==0,"No unrelated fallback for unavailable Rain");
                screens[0]=new Size(1920,1080);
                c.Select("Night");Wait(()=>!c.Busy);
                Check(c.Current!=null && c.Current.Theme=="Night","Restore matching cached Night photo");
                c.Preview(sunset);
                Check(c.Heading=="Photo preview" && c.Selection=="Night","Manual history does not inherit a theme label");
                lib.ManualPreview=false;
                sunset.Id="wm-145335742";
                sunset.Theme="Night";
                lib.Save();
            }
            using(var c=new Controller(Library.Open(lib.Root),(a,b,m,colors)=>writes++,true,()=>screens[0]))
            {
                c.Initialize();Wait(()=>!c.Busy);
                Check(c.Current!=null && c.Current.Id=="starter-night" && writes==0,"Reject cached sunset despite Night ID after restart");
            }
        }

        static void Behavior(Library lib)
        {
            var writes=new List<string>();
            Size screen=new Size(1920,1080);
            var layouts=new List<Framing>();
            using(var c=new Controller(lib,(file,dir,mode,colors)=>{writes.Add(file);layouts.Add(mode);},true,()=>screen))
            using(var main=new MainForm(c))
            {
                c.Initialize(); Wait(()=>!c.Busy);
                Check(!c.Running && c.Current!=null && writes.Count==0 && c.Minutes==120,"Safe first launch");
                Check(main.Text=="Negar" && main.Icon!=null && c.TrayIcon!=null,"Negar window and tray icons");
                using(var stream=typeof(Brand).Assembly.GetManifestResourceStream("Negar.ico"))
                using(var data=new BinaryReader(stream))
                {
                    Check(data.ReadUInt16()==0 && data.ReadUInt16()==1 && data.ReadUInt16()==10,"Ten native Windows icon frames");
                    foreach(int edge in new[]{16,20,24,32,40,48,64,96,128,256})
                    {
                        int extent=edge%256;
                        Check(data.ReadByte()==extent && data.ReadByte()==extent,"Embedded icon at "+edge+" pixels");
                        data.ReadBytes(14);
                    }
                }
                foreach(int dpi in new[]{96,120,144,192})
                foreach(var size in new[]{new Size(196,85),new Size(173,64)})
                using(var logo=Brand.Header(size.Width*dpi/96,size.Height*dpi/96))
                {
                    int left=0,right=0,top=logo.Height,bottom=0;
                    bool clear=true;
                    for(int y=0;y<logo.Height;y++) for(int x=0;x<logo.Width;x++)
                    {
                        if(logo.GetPixel(x,y).A<100) continue;
                        if(x==0 || y==0 || x==logo.Width-1 || y==logo.Height-1)clear=false;
                        if(x<logo.Width*.42)left++;else {right++;top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
                    }
                    double center=(top+bottom+1.0)/(2*logo.Height);
                    Check(center>.54 && center<.59,"Optically balanced text at "+dpi+" DPI");
                    Check(clear && left>300 && right>200,"Unclipped arch and Latin name at "+dpi+" DPI, width "+logo.Width);
                }
                Render(main,"Negar");
                var first=c.Current;
                Check(c.Mode==Framing.Fill,"Fill is the default on new installations");
                c.Mode=Framing.Fit;
                Render(main,"WholePhoto");
                Check(Library.Open(lib.Root).Mode==Framing.Fit && c.Current==first && writes.Count==0,
                    "Fit persists without changing wallpaper or preview selection");
                c.Mode=Framing.Fill;
                c.ToggleFavorite();
                c.Next();Wait(()=>!c.Busy);
                var second=c.Current;
                Check(first!=second && writes.Count==0,"Offline fallback and preview only");
                c.ToggleFavorite();
                c.Previous();
                Check(c.Current==first,"Previous photo");
                c.Minutes=37;
                main.Show();
                DialogCheck(main,"Favorites",typeof(GalleryForm),delegate(Form dialog)
                {
                    ((Button)dialog.Controls.Find("GalleryCard0",true).Single()).PerformClick();
                    ((Button)dialog.Controls.Find("GalleryPreview",true).Single()).PerformClick();
                });
                Wait(()=>!c.Busy);
                Check(c.Current==second && c.Favorite,"Favorites-only preview");
                DialogCheck(main,"Settings",typeof(SettingsForm),delegate(Form dialog)
                {
                    ((Button)dialog.Controls.Find("SettingsFit",true).Single()).PerformClick();
                    ((Button)dialog.Controls.Find("SettingsRotation",true).Single()).PerformClick();
                    ((Button)dialog.Controls.Find("SettingsEvery50",true).Single()).PerformClick();
                    Check(((SettingsForm)dialog).Minutes==50,"Rotation preset updates visible settings");
                    ((NumericUpDown)dialog.Controls.Find("SettingsMinutes",true).Single()).Value=37;
                    ((Button)dialog.Controls.Find("SettingsApp",true).Single()).PerformClick();
                    Check(dialog.Controls.Find("SettingsOffline",true).Single().Visible,"App & sources exposes the offline switch");
                    ((CheckBox)dialog.Controls.Find("SettingsOffline",true).Single()).Checked=true;
                    ((Button)dialog.Controls.Find("SettingsSave",true).Single()).PerformClick();
                });
                Check(c.Mode==Framing.Fit && Library.Open(lib.Root).LocalOnly,"Settings save, layout and offline mode");
                c.Mode=Framing.Fill;
                main.Hide();
                var album=new Album{Name="Skylines"};
                album.Keys.Add(first.Key);
                album.Keys.Add(second.Key);
                lib.Albums.Add(album);
                lib.Albums.Add(new Album{Name="Coast"});
                c.Select(album.Name);Wait(()=>!c.Busy);
                Check(c.Current==first && !c.Running,"Playlist preview");
                c.ToggleRun();Wait(()=>!c.Busy);
                Check(c.Running && writes.Count==1 && writes[0]==first.File,"Start writes once via test adapter");
                c.Tick();
                Check(writes.Count==1 && c.Due>DateTime.Now.AddMinutes(36),"No early change");
                lib.DeadlineUtc=DateTime.UtcNow.AddSeconds(-1);
                c.Tick();Wait(()=>!c.Busy);
                Check(writes.Count==2 && writes.Last()==second.File,"Due timer rotates playlist");
                c.ToggleRun();lib.DeadlineUtc=DateTime.UtcNow.AddHours(-1);c.Tick();
                Check(!c.Running && writes.Count==2,"Pause blocks scheduled changes");
                main.Show();
                DialogCheck(main,"Favorites",typeof(GalleryForm),delegate(Form gallery)
                {
                    ((Button)gallery.Controls.Find("GalleryCard1",true).Single()).PerformClick();
                    ((Button)gallery.Controls.Find("GalleryApply",true).Single()).PerformClick();
                });
                Wait(()=>!c.Busy);
                Check(writes.Count==3 && writes.Last()==first.File && !c.Running,
                    "Favorites sets the selected image through the test writer");
                DialogCheck(main,"Gallery",typeof(GalleryForm),delegate(Form playlists)
                {
                    playlists.Controls.OfType<ListBox>().Single().SelectedIndex=0;
                    Check(playlists.Controls.OfType<ListBox>().Single().SelectedIndex==0,"Gallery opens the first personal collection");
                    ((Button)playlists.Controls.Find("GalleryCard1",true).Single()).PerformClick();
                    playlists.Controls.OfType<Button>().Single(b=>b.Text=="Play playlist").PerformClick();
                });
                Wait(()=>!c.Busy);
                Check(c.Running && c.Selection=="Skylines" && writes.Count==4 && writes.Last()==second.File,
                    "Play playlist starts rotation with its selected image");
                c.ToggleRun();
                main.Hide();
                writes.RemoveRange(2,2);
                layouts.RemoveRange(2,2);
                GalleryChecks.Run(lib,c.Icon);
                PlaylistChecks.Run();
                Check(true,"Playlist creation, rename, add, remove, preview, play and deletion");
                Check(layouts.All(m=>m==Framing.Fill),"Automatic playback passes Fill to the desktop adapter");
                c.Mode=Framing.Fit;
                c.Apply();Wait(()=>!c.Busy);
                c.Mode=Framing.Fill;
                c.Apply();Wait(()=>!c.Busy);
                Check(writes.Count==4 && writes[2]==writes[3] && layouts[2]==Framing.Fit && layouts[3]==Framing.Fill,
                    "Reapply the same cached image in either mode");
                writes.RemoveRange(2,2);
                screen=new Size(3840,2160);
                c.Apply();Wait(()=>!c.Busy);
                Check(writes.Count==2 && c.Status.Contains("unchanged"),"Manual apply rechecks a changed screen");
                c.Next();Wait(()=>!c.Busy);
                Check(c.Current==first,"Playlist skips a smaller cached photo at 4K");
                c.Previous();c.Apply();Wait(()=>!c.Busy);
                Check(c.Current==second && writes.Count==2,"History cannot bypass resolution limits");
                int w=second.Width,h=second.Height;
                second.Width=5120;second.Height=2880;
                c.Apply();Wait(()=>!c.Busy);
                Check(writes.Count==2 && c.Status.Contains("unchanged"),"Decoded pixels override inflated metadata");
                second.Width=w;second.Height=h;
                screen=new Size(7680,4320);
                c.NextOnDesktop();Wait(()=>!c.Busy);
                Check(writes.Count==2 && c.Status.Contains("unchanged"),"No qualifying playlist photo leaves desktop alone");
                screen=new Size(1920,1080);
                c.Next();Wait(()=>!c.Busy);
                using(var gallery=new GalleryForm(lib,c.Icon,true)) Render(gallery,"Gallery");
                using(var preferences=new SettingsForm(c)) Render(preferences,"Settings");
                using(var playlist=new GalleryForm(lib,c.Icon)) {playlist.OpenPlaylists(); Render(playlist,"Playlists");}
                using(var mixer=new MixForm(lib.Mix,c.Icon)) Render(mixer,"Mix");
                album.Keys.Remove(first.Key);
                lib.Favorites.Remove(second.Key);
                for(int i=1;i<=12;i++) lib.Remember(Sample(lib,i));
                lib.Prune(0);lib.Save();
                var copy=Library.Open(lib.Root);
                Check(copy.Favorites.Single()==first.Key && copy.Get(first.Key)!=null &&
                    copy.Albums[0].Keys.Single()==second.Key && copy.Get(second.Key)!=null,
                    "Independent favorite and playlist survive eviction and restart");
                Check(copy.Minutes==37 && copy.Albums.Count==2 && copy.Mix.SequenceEqual(lib.Mix) &&
                    copy.Selection=="Skylines" && !copy.Running,"Settings persist");
                Check(copy.History.Take(10).All(id=>copy.Photos.Any(p=>p.Id==id)) && copy.Photos.Count==12,
                    "Ten recent images pinned, older unprotected images evicted");
                copy.Save();
                string settings=Path.Combine(lib.Root,"Library.xml");
                string xml=File.ReadAllText(settings);
                Check(xml.Contains("<Mode>Fill</Mode>"),"Layout saved in user library");
                File.WriteAllText(settings,xml.Replace("<Mode>Fill</Mode>",""));
                var upgraded=Library.Open(lib.Root);
                Check(upgraded.Mode==Framing.Fill && !upgraded.Recovered && upgraded.Minutes==37 &&
                    upgraded.History.SequenceEqual(copy.History) &&
                    upgraded.CurrentKey==copy.CurrentKey && upgraded.Favorites.SequenceEqual(copy.Favorites) &&
                    upgraded.Albums.Count==2 && upgraded.Selection==copy.Selection,
                    "1.0 upgrade defaults to Fill and retains settings, favorites, playlists and current photo");
                File.WriteAllText(Path.Combine(lib.Root,"Library.xml"),"<broken>");
                var recovery=Library.Open(lib.Root);
                Check(recovery.Recovered && !recovery.Running && recovery.Favorites.Count==1,"Damaged library recovers paused");
            }
        }

        static void DialogCheck(Form owner,string title,Type expected,Action<Form> act,Action launch=null)
        {
            bool ran=false;
            Exception failure=null;
            using(var t=new System.Windows.Forms.Timer{Interval=120})
            {
                t.Tick+=delegate {
                    var child=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Modal && f.Visible);
                    if(child==null) return;
                    t.Stop();
                    try
                    {
                        if(child.GetType()!=expected || child.Owner!=owner)throw new Exception("Incorrect owner for "+title);
                        child.Opacity=0;
                        act(child);ran=true;
                    }
                    catch(Exception ex){failure=ex;}
                    finally{if(child.Visible)child.Close();}
                };
                t.Start();
                if(launch!=null)launch();
                else owner.Controls.OfType<Button>().Concat(owner.Controls.OfType<Panel>()
                    .SelectMany(p=>p.Controls.OfType<Button>())).First(b=>b.Text==title).PerformClick();
            }
            if(failure!=null) throw failure;
            Check(ran,"Correct owner and modal action for "+title);
        }

        static void UpgradeCheck(string root)
        {
            string parent=Path.Combine(root,"profiles");
            string old=Path.Combine(parent,"OtherFolder");
            var sample=Library.Open(old);
            var photo=Sample(sample,3);
            sample.Remember(photo);
            sample.Favorites.Add(photo.Key);
            sample.Albums.Add(new Album{Name="Skies",Keys=new List<string>{photo.Key}});
            sample.Selection="Skies";sample.Mode=Framing.Fit;sample.Minutes=73;
            sample.Save();
            var original=File.ReadAllBytes(Path.Combine(old,"Library.xml"));
            string unrelated=Path.Combine(parent,"Unrelated");
            Directory.CreateDirectory(Path.Combine(unrelated,"Photos"));
            File.WriteAllText(Path.Combine(unrelated,"Library.xml"),"<Library><Albums/></Library>");
            var trial=Library.Open(Path.Combine(parent,"Negar-Logo03A-Preview"));
            trial.Minutes=11;
            trial.Save();
            var migrated=Upgrade.Open(parent);
            Check(migrated.Minutes!=11,"Exclude logo trials from first-run library discovery");
            Check(migrated.Mode==Framing.Fit && migrated.Minutes==73 && migrated.History.Single()==photo.Id &&
                migrated.Albums.Single().Keys.Single()==photo.Key && migrated.Favorites.Single()==photo.Key &&
                migrated.Selection=="Skies" && migrated.CurrentKey==photo.Key && migrated.Root==Path.Combine(parent,"Negar")
                && File.ReadAllBytes(migrated.Photos.Single().File).SequenceEqual(File.ReadAllBytes(photo.File)),
                "Schema discovery copies saved settings, history, favorites, playlist and image");
            migrated.Minutes=92;migrated.Save();
            Check(Upgrade.Open(parent).Minutes==92 && original.SequenceEqual(File.ReadAllBytes(Path.Combine(old,"Library.xml"))),
                "Existing destination wins and original data stays intact");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Control.CheckForIllegalCrossThreadCalls=true;
                var root=Path.GetFullPath("bin/run-"+Guid.NewGuid().ToString("N"));
                try
                {
                    var lib=Library.Open(root);
                    UpgradeCheck(root);
                    Exception failure=null;
                    using(var loop=new ApplicationContext())
                    using(var pump=new Control())
                    {
                        var handle=pump.Handle;
                        pump.BeginInvoke(new Action(delegate
                        {
                            try {LibraryUpdateChecks(root);ReleaseChecks(root);IntervalChecks(root);Behavior(lib);Discovery(Library.Open(Path.Combine(root,"Discovery")));}
                            catch(Exception error){failure=error;}
                            finally {loop.ExitThread();}
                        }));
                        Application.Run(loop);
                    }
                    if(failure!=null) throw failure;
                    var restored=Library.Open(root);
                    int writes=0;
                    var controller=new Controller(restored,(path,folder,mode,colors)=>writes++,true,()=>new Size(1920,1080));
                    using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
                    using(var app=new TrayApp(restored,signal,true,controller))
                    using(var exit=new System.Windows.Forms.Timer{Interval=600})
                    {
                        exit.Tick+=delegate{
                            exit.Stop();
                            try {
                                controller.Owner.Opacity=0;
                                controller.Owner.ShowInTaskbar=false;
                                var trayMenu=(ContextMenuStrip)typeof(TrayApp).GetField("menu",
                                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(app);
                                foreach(string label in new[]{"Favorites","Gallery","Settings","Gallery","Favorites"})
                                {
                                    Type type=label=="Settings"?typeof(SettingsForm):typeof(GalleryForm);
                                    DialogCheck(controller.Owner,"tray "+label,type,f=>f.Close(),
                                        ()=>trayMenu.Items.Cast<ToolStripItem>().Single(i=>i.Text==label).PerformClick());
                                    controller.Owner.Hide();
                                    Wait(()=>!controller.Busy);
                                }
                            }
                            catch(Exception e){failure=e;}
                            finally{app.ExitThread();}
                        };
                        exit.Start();
                        Application.Run(app);
                        if(failure!=null) throw failure;
                        Check(writes==0 && !controller.Busy && !string.IsNullOrEmpty(controller.Status),
                            "Hidden tray startup and clean exit with a test writer");
                    }
                    ValidateImages(lib);
                    Providers(args.Contains("True"),lib);
                    Console.WriteLine(passed+" checks passed");
                }
                finally{if(Directory.Exists(root)) Directory.Delete(root,true);}
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
