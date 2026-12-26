using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Negar
{
    internal static partial class Tests
    {
        static Color PreviewCenter(Control panel)
        {
            using(var bitmap=new Bitmap(panel.Width,panel.Height))
            {
                panel.DrawToBitmap(bitmap,panel.ClientRectangle);
                return bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
            }
        }

        static void ReleaseChecks(string root)
        {
            using(var src=new Bitmap(320,180))
            {
                using(var g=Graphics.FromImage(src))g.Clear(Color.FromArgb(142,92,55));
                foreach(var mode in new[]{Framing.Fill,Framing.Fit})
                {
                    var neutral=src.GetPixel(70,50);
                    foreach(var edit in new[]{default(Adjustments),new Adjustments{Brightness=50},new Adjustments{Contrast=40},
                        new Adjustments{Saturation=-100},new Adjustments{Warmth=-65}})
                    using(var preview=Desktop.Preview(src,src.Size,mode,edit))
                    using(var wall=Desktop.Compose(src,320,180,mode,edit))
                    {
                        var changed=wall.GetPixel(70,50);
                        Check(changed==preview.GetPixel(70,50) && (changed==neutral)==edit.Equals(default(Adjustments)),
                            mode+" neutral identity or active change matches wallpaper");
                        if(edit.Saturation==-100)Check(Math.Abs(changed.R-changed.B)<=1,"Full desaturation reaches grayscale");
                    }
                    Check(src.GetPixel(70,50)==neutral,"Color adjustments leave original pixels untouched");
                }
            }

            var lib=Library.Open(Path.Combine(root,"Release"));
            var p=Sample(lib,4);
            lib.Remember(p);
            lib.LocalOnly=true;
            var bytes=File.ReadAllBytes(p.File);
            var writes=new List<Adjustments>();
            string output=Path.Combine(root,"render.bmp");
            var expected=new Adjustments{Brightness=-32,Contrast=20,Saturation=-55,Warmth=-28};
            using(var c=new Controller(lib,(file,dir,framing,colors)=>{
                writes.Add(colors);
                if(!File.Exists(output))using(var original=Image.FromFile(file))
                    Desktop.Save(original,new Size(320,180),output,framing,colors);
            },true,()=>new Size(320,180)))
            using(var main=new MainForm(c){Opacity=0,ShowInTaskbar=false})
            {
                c.Initialize();main.Show();
                main.Size=main.MinimumSize;
                DialogCheck(main,"Gallery",typeof(GalleryForm),dialog=>{
                    Check(dialog.Controls.Find("GalleryManage",true).Single().Visible &&
                        dialog.Controls.Find("GalleryLikes",true).Single().Visible,
                        "Gallery offers creation and favorites even with imported photos");
                });
                DialogCheck(main,"Add to playlist",typeof(PlaylistForm),dialog=>{
                    dialog.Controls.OfType<TextBox>().Single().Text="Weekends";
                    dialog.Controls.OfType<Button>().Single(b=>b.Text=="Create & add").PerformClick();
                });
                Check(Library.Open(lib.Root).Albums.Single().Keys.Single()==p.Key && writes.Count==0,
                    "Compact home saves the displayed photo directly to a new playlist");
                DialogCheck(main,"Add to playlist",typeof(PlaylistForm),dialog=>{
                    Check(!dialog.Controls.OfType<Button>().Single(b=>b.Text=="Add photo").Enabled,
                        "Destination picker prevents duplicate membership");
                });
                DialogCheck(main,"Gallery",typeof(GalleryForm),dialog=>{
                    Func<string,Button> button=n=>(Button)dialog.Controls.Find("Gallery"+n,true).Single();
                    dialog.Controls.OfType<ListBox>().Single().SelectedIndex=0;
                    button("AddPhotos").PerformClick();
                    string file=Path.GetFullPath("assets/city.jpg");
                    var task=((GalleryForm)dialog).ImportFiles(new[]{file,file,Path.Combine(root,"missing.jpg")});
                    Wait(()=>task.IsCompleted);
                    task.GetAwaiter().GetResult();
                    Check(button("Confirm").Text=="Add 1 photo" && button("Confirm").Enabled,
                        "Import skips duplicates and unreadable files and selects the new photo");
                    button("Confirm").PerformClick();
                });
                Check(Library.Open(lib.Root).Albums.Single().Keys.Count==2 && c.Current==p && writes.Count==0,
                    "Imported album members persist without changing the displayed photo");
                Check(c.Adjustments.Equals(default(Adjustments)),"Existing library starts with neutral adjustments");
                DialogCheck(main,"Settings",typeof(SettingsForm),dialog=>{
                    Func<string,Control> get=n=>dialog.Controls.Find("Settings"+n,true).Single();
                    ((Button)get("Photo")).PerformClick();
                    var preview=get("Preview");
                    Wait(()=>PreviewCenter(preview).R>210);
                    var before=PreviewCenter(preview);
                    ((TrackBar)get("Brightness")).Value=-32;
                    ((TrackBar)get("Contrast")).Value=20;
                    ((TrackBar)get("Saturation")).Value=-55;
                    ((TrackBar)get("Warmth")).Value=-28;
                    Check(get("ContrastValue").Text=="+20" && PreviewCenter(preview)!=before,"All four sliders update the live image and numeric readout");
                    ((Button)get("Save")).PerformClick();
                });
                Check(writes.Count==0 && !c.Running && Library.Open(lib.Root).Adjustments.Equals(expected),
                    "Save updates preview and survives restart without a wallpaper write");
                DialogCheck(main,"Settings",typeof(SettingsForm),dialog=>{
                    ((Button)dialog.Controls.Find("SettingsPhoto",true).Single()).PerformClick();
                    ((Button)dialog.Controls.Find("SettingsReset",true).Single()).PerformClick();
                    Check(((SettingsForm)dialog).Adjustments.Equals(default(Adjustments)),"Reset restores four neutral values");
                    ((Button)dialog.Controls.Find("SettingsCancel",true).Single()).PerformClick();
                });
                Check(c.Adjustments.Equals(expected),"Cancel discards reset");
                c.Apply();Wait(()=>!c.Busy);
                using(var actual=new Bitmap(output))
                using(var input=Image.FromFile(p.File))
                using(var preview=Desktop.Preview(input,actual.Size,c.Mode,expected))
                    Check(writes.Single().Equals(expected) && actual.GetPixel(160,90)==preview.GetPixel(160,90) &&
                        File.ReadAllBytes(p.File).SequenceEqual(bytes),"Same photo apply uses adjusted preview pixels and preserves original");
                var nav=main.Controls.OfType<Panel>().SelectMany(panel=>panel.Controls.OfType<Button>()).ToList();
                Check(nav.Count(b=>b.Text=="Neon")==1 && !nav.Any(b=>b.Text=="Mountains" || b.Text=="Forest"),"Single Neon and consolidated Landscapes in sidebar");
                Check(nav.Count(b=>b.Text=="Gallery")==1 && !nav.Any(b=>b.Text=="Playlists" || b.Text=="Photo gallery") &&
                    nav.Any(b=>b.Text=="Moments"),"One gallery shortcut and a Moments theme");
                nav.Single(b=>b.Text=="Neon").PerformClick();Wait(()=>!c.Busy,45000);
                Check(c.Selection=="Neon" && c.Current!=null && c.Current.Width==5120 &&
                    lib.Photos.Count(item=>Sources.Matches(item,Library.Neon))==3,"Offline Neon presents three native 5K illustrations");
                DialogCheck(main,"Gallery",typeof(GalleryForm),dialog=>{
                    Func<string,Button> button=n=>(Button)dialog.Controls.Find("Gallery"+n,true).Single();
                    Check(!dialog.Controls.Find("GalleryNeon",true).Any() && button("Card2").Visible &&
                        button("All").Visible && button("Likes").Visible && button("Recent").Visible && button("Imports").Visible,
                        "Gallery has collection filters only, with Neon photos still available");
                    dialog.Controls.OfType<ListBox>().Single().SelectedIndex=0;
                    button("AddPhotos").PerformClick();
                    Check(!dialog.Controls.Find("GalleryNeon",true).Any(),"No Neon shortcut in playlist picker");
                    button("Cancel").PerformClick();
                });
                c.ToggleRun();
                Wait(()=>!c.Busy);
                var first=c.Current;
                Check(c.Running && writes.Count==2 && c.Selection==Library.Neon,"Neon starts rotation from the main theme controls");
                lib.DeadlineUtc=DateTime.UtcNow.AddSeconds(-1);
                c.Tick();Wait(()=>!c.Busy,30000);
                Check(c.Current!=first && c.Current.Theme==Library.Neon && writes.Count==3 &&
                    writes.Skip(1).All(x=>x.Equals(default(Adjustments))),"Neon timer avoids repeats and leaves new photos neutral");
                c.ToggleRun();
                var cycle=new HashSet<string>{c.Current.Id};
                for(int n=0;n<2;n++)
                {
                    c.Next();Wait(()=>!c.Busy);cycle.Add(c.Current.Id);
                }
                Check(cycle.Count==3,"Offline Neon cycles through every scene before repeating");
            }
            var restored=Library.Open(lib.Root);
            Check(restored.Selection==Library.Neon && !restored.Running && restored.Adjustments.Equals(default(Adjustments)) && restored.For(p).Equals(expected),
                "Neon selection and adjustment values persist");
            restored.Albums.Add(new Album{Name="Neon",Keys=new List<string>{p.Key}});
            restored.Mix=new List<string>{"Mountains","Forest"};
            restored.Save();
            restored=Library.Open(lib.Root);
            Check(restored.Selection=="Neon (personal)" && restored.SelectedKeys().Single()==p.Key &&
                restored.Mix.SequenceEqual(new[]{"Mountains","Forest"}),"Preserve a preexisting Neon album and older theme mix");
            using(var source=new Sources(true))
            {
                var landscape=source.SearchAsync("Landscapes",1920,1080,CancellationToken.None).Result;
                foreach(string theme in new[]{"Forest","Mountains"})
                {
                    var original=source.SearchAsync(theme,1920,1080,CancellationToken.None).Result;
                    Check(original.All(x=>landscape.Any(y=>y.Id==x.Id) && Sources.Matches(x,"Landscapes")),theme+" catalog and cache appear in Landscapes");
                }
            }
            Check(Sources.AcceptTags(Library.Neon,new HashSet<string>{"cyberpunk","cityscape"}) &&
                !Sources.AcceptTags(Library.Neon,new HashSet<string>{"anime girls","scenery","anime games"}) &&
                !Sources.AcceptTags(Library.Neon,new HashSet<string>{"photography","cityscape"}),"Neon scene filters reject unrelated and character-focused entries");
        }
    }
}
