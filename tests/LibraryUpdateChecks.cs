using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;

namespace Negar
{
    internal static partial class Tests
    {
        static void LibraryUpdateChecks(string root)
        {
            var lib=Library.Open(Path.Combine(root,"PerPhoto"));
            var p=Sample(lib,2);
            var q=Sample(lib,3);
            lib.Remember(p);lib.Favorites.Add(q.Key);
            lib.Albums.Add(new Album{Name="Moments",Keys=new List<string>{p.Key}});
            lib.Selection="Moments";lib.Save();
            string path=Path.Combine(lib.Root,"Library.xml");
            File.WriteAllText(path,File.ReadAllText(path).Replace("</Library>",
                "<Adjustments><Brightness>34</Brightness><Warmth>12</Warmth></Adjustments></Library>"));
            lib=Library.Open(lib.Root);
            Check(lib.Adjustments.Brightness==34 && lib.For(q).Warmth==0 && lib.Selection=="Moments (personal)",
                "Migrate old global colors only to the last photo and preserve a Moments playlist");
            lib.Selection="Discover";lib.ManualPreview=true;
            var writes=new List<Adjustments>();
            using(var c=new Controller(lib,(file,dir,mode,colors)=>writes.Add(colors),true,()=>new Size(320,180)))
            using(var main=new MainForm(c){Opacity=0,ShowInTaskbar=false})
            {
                c.Initialize();main.Show();Wait(()=>!c.Busy);
                c.ObserveNetwork(true,TimeSpan.Zero);
                c.ObserveNetwork(false,TimeSpan.FromSeconds(1));
                c.ObserveNetwork(true,TimeSpan.FromMilliseconds(1500));
                Check(c.Connection=="" && !main.Controls.Find("Connection",true).Single().Visible,"A half-second network drop stays silent");
                c.ObserveNetwork(false,TimeSpan.FromSeconds(5));
                c.ObserveNetwork(false,TimeSpan.FromSeconds(19));
                Check(c.Connection=="","Even repeated negative samples below the grace period stay silent");
                c.ObserveNetwork(false,TimeSpan.FromSeconds(20));
                Check(c.Connection.Contains("offline") && main.Controls.Find("Connection",true).Single().Visible,"Sustained outage shows one persistent sidebar notice");
                c.InternetAvailable=()=>true;
                Wait(()=>{c.CheckNetwork();return c.Connection=="";});
                Check(!main.Controls.Find("Connection",true).Single().Visible,"Connectivity restored without restarting");
                lib.LocalOnly=true;
                c.Preview(q);Check(c.Adjustments.Equals(default(Adjustments)) && c.Connection=="Offline mode","New photo starts neutral in saved-only mode");
                lib.Adjustments=new Adjustments{Saturation=-77};
                c.Apply();Wait(()=>!c.Busy);
                c.Preview(p);c.Apply();Wait(()=>!c.Busy);
                Check(writes[0].Saturation==-77 && writes[0].Brightness==0 && writes[1].Brightness==34 && writes[1].Saturation==0,
                    "Applying different photos restores independent edits");
                var reload=Library.Open(lib.Root);
                Check(reload.For(p).Warmth==12 && reload.For(q).Saturation==-77,"Two sets of edits survive reopening");
                DialogCheck(main,"Gallery",typeof(GalleryForm),dialog=>{
                    ((Button)dialog.Controls.Find("GalleryLikes",true).Single()).PerformClick();
                    Check(dialog.Controls.Find("GalleryCard0",true).Single().AccessibleName=="Select "+q.Title &&
                        dialog.Controls.Find("GalleryPlay",true).Single().Text=="Play favorites","Favorites are browsable within Gallery");
                });
                c.Minutes=17;c.Mode=Framing.Fit;c.Startup=true;
                foreach(bool save in new[]{false,true})
                {
                    DialogCheck(main,"Settings",typeof(SettingsForm),dialog=>{
                        Func<string,Button> button=k=>(Button)dialog.Controls.Find("Settings"+k,true).Single();
                        using(var timer=new Timer{Interval=80})
                        {
                            timer.Tick+=delegate{
                                var modal=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text=="Restore defaults");
                                if(modal==null)return;
                                timer.Stop();((Button)modal.Controls.Find("SettingsConfirmDefaults",true).Single()).PerformClick();
                            };
                            timer.Start();button("Defaults").PerformClick();
                        }
                        Check(((SettingsForm)dialog).RestoreRequested && ((SettingsForm)dialog).Minutes==120,"Restore confirmation stages default settings");
                        button(save?"Save":"Cancel").PerformClick();
                    });
                    if(!save)Check(c.Startup && c.Mode==Framing.Fit && c.Minutes==17 && lib.PhotoEdits.Count==2,"Cancel after restore preserves both photo edits and preferences");
                }
                reload=Library.Open(lib.Root);
                Check(reload.PhotoEdits.Count==0 && !reload.Running && !reload.LocalOnly && !c.Startup && reload.Selection=="Discover" &&
                    reload.Minutes==120 && reload.Mode==Framing.Fill && reload.Mix.SequenceEqual(Library.DefaultMix()),"Save restores defaults and clears color adjustments");
                Check(writes.Count==2 && reload.Favorites.Single()==q.Key && reload.Albums.Single().Keys.Single()==p.Key &&
                    reload.History.Count==2 && reload.Photos.Count==2,"Reset keeps personal collections and does not apply wallpaper");
            }
            var discovery=Library.Open(Path.Combine(root,"Everything"));
            using(var c=new Controller(discovery,(file,dir,mode,colors)=>writes.Add(colors),true,()=>new Size(1920,1080)))
            {
                c.Initialize();Wait(()=>!c.Busy);
                for(int i=1;i<27;i++){c.Next();Wait(()=>!c.Busy,30000);}
                Check(discovery.History.Distinct().Count()==27 && discovery.Photos.Count(picture=>picture.Theme==Library.Neon)==3 &&
                    discovery.Photos.Count(picture=>picture.Theme==Library.Moments && picture.Width>=3840 && picture.Height>=2160)==14,"Discover plays Neon and Moments offline without repeating");
                c.Select("Moments");Wait(()=>!c.Busy);
                var first=c.Current;
                c.Next();Wait(()=>!c.Busy);
                Check(c.Current!=first && c.Current.Theme=="Moments" && first.Theme=="Moments" && first.Width>=3840 && c.Current.Width>=3840,
                    "Moments rotates full-resolution photos");
                var cycle=new HashSet<string>{first.Id,c.Current.Id};
                for(int i=2;i<14;i++){c.Next();Wait(()=>!c.Busy,30000);if(c.Current!=null && c.Current.Theme=="Moments")cycle.Add(c.Current.Id);}
                Check(cycle.Count==14,"Moments replays all 14 offline photos before repeating");
                c.Select("City");
                c.Select("Night");
                c.Select("Moments");
                Wait(()=>!c.Busy);
                Check(c.Current!=null && c.Current.Theme=="Moments" && c.Selection=="Moments","Rapid navigation supersedes older preview requests");
                PreviewCache.Clear();
                var watch=Stopwatch.StartNew();
                using(var image=PreviewCache.Thumbnail(first.File))Check(image.Width<=600 && image.Height<=600,"Bounded decoded thumbnail");
                long cold=watch.ElapsedMilliseconds;watch.Restart();
                using(var image=PreviewCache.Thumbnail(first.File))Check(image.Width==600 && PreviewCache.Bytes<=96L*1024*1024,"Shared preview cache stays within budget");
                Console.WriteLine("Thumbnail ms, cold "+cold+", repeat "+watch.ElapsedMilliseconds);
                using(var neutral=PreviewCache.Frame(first.File,new Size(320,180),Framing.Fill,default(Adjustments)))
                using(var edit=PreviewCache.Frame(first.File,new Size(320,180),Framing.Fill,new Adjustments{Brightness=50}))
                    Check(neutral.GetPixel(10,10)!=edit.GetPixel(10,10),"Cached previews isolate each adjustment");
            }
        }
    }
}
