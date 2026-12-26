using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

namespace Negar
{
    // Runs on the STA message loop with only in-memory records and bundled fixtures.
    internal static class PlaylistChecks
    {
        static Button ButtonNamed(Form f,string text)
        {
            return f.Controls.OfType<Button>().Single(b=>b.Text==text);
        }

        static void Expect(bool condition,string detail)
        {
            if(!condition) throw new InvalidOperationException("Playlist test failed: "+detail);
        }

        static void Prompt(GalleryForm f,string button,string title,string value,string confirm)
        {
            Exception failure=null;
            bool visited=false;
            using(var t=new Timer { Interval=65 })
            {
                t.Tick+=delegate
                {
                    var modal=Application.OpenForms.Cast<Form>().FirstOrDefault(w=>w.Text==title);
                    if(modal==null) return;
                    t.Stop();
                    visited=true;
                    try
                    {
                        if(value!=null)
                        {
                            var input=modal.Controls.OfType<TextBox>().Single();
                            input.Text="Mountains";
                            ButtonNamed(modal,confirm).PerformClick();
                            Expect(modal.DialogResult==DialogResult.None,"reserved name");
                            input.Text=value;
                        }
                        ButtonNamed(modal,confirm).PerformClick();
                        Expect(modal.DialogResult==DialogResult.OK,"confirmation");
                    }
                    catch(Exception ex){ failure=ex; modal.Close(); }
                };
                t.Start();
                ButtonNamed(f,button).PerformClick();
            }
            if(failure!=null) throw failure;
            Expect(visited,"modal "+title);
        }

        static void Edit(Form owner, Library lib, Action<GalleryForm> scenario,
            Action<GalleryForm> after=null)
        {
            using(var form=new GalleryForm(lib,SystemIcons.Application){Opacity=0})
            {
                form.OpenPlaylists();
                Exception failure=null;
                bool visited=false;
                form.Shown+=delegate { form.BeginInvoke(new Action(delegate {
                    visited=true;
                    try { scenario(form); }
                    catch(Exception ex){ failure=ex; }
                    finally { if(form.Visible && form.DialogResult==DialogResult.None) form.Close(); }
                }));};
                Expect(Form.ActiveForm!=form,"constructing dialog must not activate it");
                form.ShowDialog(owner);
                if(failure!=null) throw failure;
                Expect(visited,"shown");
                if(after!=null) after(form);
            }
        }

        public static void Run()
        {
            var lib=new Library();
            using(var owner=new Form{Opacity=0,ShowInTaskbar=false})
            {
                owner.Show();
                Edit(owner,lib,f=>{
                    Expect(!ButtonNamed(f,"Play playlist").Enabled,"empty collection");
                    Prompt(f,"Create playlist","Create playlist","Skylines","Create");
                    lib.Selection="Skylines";
                    Prompt(f,"Rename","Rename playlist","City lights","Save");
                    Expect(lib.Selection=="City lights","active playlist follows a rename");
                    Prompt(f,"Create playlist","Create playlist","Alpine views","Create");
                    Expect(lib.Albums.Count==2 && lib.Albums[0].Name=="City lights","create and rename");
                });
                for(int i=0;i<30;i++)
                {
                    var p=new Photo{Title="Photo "+i,Id="id-"+i,Key="key-"+i,Provider="Local photo",
                        Width=2300,Height=1528,File=Path.GetFullPath("assets/city.jpg")};
                    lib.Photos.Add(p);
                    lib.Favorites.Add(p.Key);
                    lib.History.Add(p.Id);
                }
                foreach(int index in new[]{0,1})
                {
                    Edit(owner,lib,f=>{
                        var list=f.Controls.OfType<ListBox>().Single();
                        list.SelectedIndex=index;
                        Func<string,Button> button=n=>(Button)f.Controls.Find("Gallery"+n,true).Single();
                        button("AddPhotos").PerformClick();
                        button("Likes").PerformClick();
                        var scroll=(VScrollBar)f.Controls.Find("GalleryScroll",true).Single();
                        Expect(scroll.Visible && button("Card4").Visible,"scrollable favorites");
                        scroll.Value=scroll.Maximum+1-scroll.LargeChange;
                        var oldest=f.Controls.Find("GalleryGrid",true).Single().Controls.OfType<Button>()
                            .Single(b=>b.Visible && b.AccessibleName=="Select Photo 0");
                        oldest.PerformClick();
                        button("All").PerformClick();
                        button("Card"+index).PerformClick();
                        Expect(button("Confirm").Text=="Add 2 photos","multi-selection across sources");
                        f.Size=f.MinimumSize;
                        Expect(button("Cancel").Right<button("Confirm").Left,"no overlap in compact picker");
                        button("Confirm").PerformClick();
                        var album=lib.Albums[index];
                        Expect(album.Keys.Count==2 && album.Keys[1]=="key-0","both photos in chosen playlist");
                        button("AddPhotos").PerformClick();
                        Expect(button("Card0").AccessibleName!="Select Photo "+(29-index),"hide existing photos");
                        button("Card1").PerformClick();button("Cancel").PerformClick();
                        Expect(album.Keys.Count==2,"cancel discards staged selections");
                        button("Card1").PerformClick();button("Playlist").PerformClick();
                        Expect(album.Keys.Count==1 && lib.Favorites.Count==30,"remove independently");
                        button("Undo").PerformClick();
                        Expect(album.Keys.Count==2 && album.Keys[1]=="key-0","undo restores order");
                        button("Card0").PerformClick();
                        button(index==0 ? "Preview" : "Play").PerformClick();
                    },f=>Expect(f.AlbumChosen==lib.Albums[index].Name && f.PlayChosen==(index==1) &&
                        f.Chosen==lib.Photos[29-index],"preview or play chosen photo"));
                }
                Edit(owner,lib,f=>{
                    lib.Running=true;
                    Prompt(f,"Delete playlist","Delete playlist",null,"Delete");
                    Expect(lib.Albums.Count==1 && lib.Albums[0].Keys.Count==2 &&
                        lib.Favorites.Count==30 && !lib.Running && lib.Selection=="Discover","delete independently and pause");
                });
                using(var dialog=new GalleryForm(lib,SystemIcons.Application,true){Opacity=0})
                {
                    dialog.Show(owner);
                    using(var timer=new Timer{Interval=55})
                    {
                        timer.Tick+=delegate{
                            var modal=Application.OpenForms.OfType<PlaylistForm>().FirstOrDefault();
                            if(modal==null)return;
                            timer.Stop();
                            ButtonNamed(modal,"Add photo").PerformClick();
                            if(modal.Visible)modal.Close();
                        };
                        timer.Start();
                        ButtonNamed(dialog,"Add to playlist").PerformClick();
                        Expect(dialog.Visible && lib.Albums[0].Keys.Contains("key-29"),"favorites saves directly without closing");
                    }
                }
            }
        }
    }
}
