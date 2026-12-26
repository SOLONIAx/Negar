using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Negar
{
    internal static class GalleryChecks
    {
        static void Check(bool success,string label)
        {
            Tests.Check(success,"Gallery · "+label);
        }
        static Button Button(Form dialog,string suffix)
        {
            return (Button)dialog.Controls.Find("Gallery"+suffix,true).Single();
        }

        // Real modal dialogs, synthetic membership and the isolated test library's files.
        // Never start the live controller or call the Windows wallpaper adapter.
        public static void Run(Library source,Icon icon)
        {
            var lib=new Library();
            var samples=source.Photos.Where(p=>System.IO.File.Exists(p.File)).Take(2).ToArray();
            if(samples.Length<2) throw new InvalidOperationException("Two sample photos required.");
            for(int i=0;i<37;i++)
            {
                var sample=samples[i%2];
                var p=new Photo{Title=sample.Title+" #"+i,File=sample.File,Id="sample"+i,
                    Key=i.ToString("x64"),Width=sample.Width,Height=sample.Height,Provider=i==2?"Local photo":"Online"};
                lib.Photos.Add(p);
                lib.Favorites.Add(p.Key);
                lib.History.Insert(0,p.Id);
            }

            using(var owner=new Form{ShowInTaskbar=false,Opacity=0})
            {
                owner.Show();
                foreach(string action in new[]{"Preview","Apply","Play","Missing","Empty"})
                using(var dialog=new GalleryForm(lib,icon,true){Opacity=0,ShowInTaskbar=false})
                {
                    Exception error=null;
                    string chosen=null;
                    Check(!dialog.IsHandleCreated,"No premature handle before "+action);
                    dialog.Shown+=delegate
                    {
                        dialog.BeginInvoke(new Action(delegate
                        {
                            try
                            {
                                if(action=="Preview")
                                {
                                    var scroll=(VScrollBar)dialog.Controls.Find("GalleryScroll",true).Single();
                                    Check(scroll.Visible && Button(dialog,"Card4").Visible,"Multiple visible favorites and vertical scrolling");
                                    scroll.Value=scroll.Maximum+1-scroll.LargeChange;
                                    var oldest=dialog.Controls.Find("GalleryGrid",true).Single().Controls.OfType<Button>()
                                        .Single(b=>b.Visible && b.AccessibleName.EndsWith("#0"));
                                    oldest.PerformClick();
                                    Check(oldest.Bounds.Top>=0 && oldest.Bottom<=oldest.Parent.Height,"Last of 37 favorites scrolls fully into view");
                                    ((Button)oldest.Controls[0]).PerformClick();
                                    Check(lib.Favorites.Count==36 && !lib.Favorites.Contains(lib.Photos[0].Key),"Heart removes the selected photo at the bottom");
                                    Check(!dialog.Controls.Find("GalleryRecent",true).Any() &&
                                        !dialog.Controls.Find("GalleryAlbums",true).Any() &&
                                        !dialog.Controls.Find("GalleryFavorites",true).Any(),
                                        "Favorites is a standalone window with no gallery tabs");
                                    dialog.Size=dialog.MinimumSize;
                                    dialog.Refresh();
                                }
                                if(action=="Missing")
                                {
                                    Check(!Button(dialog,"Apply").Enabled && !Button(dialog,"Preview").Enabled,
                                        "A missing saved image cannot be applied");
                                    Button(dialog,"Heart0").PerformClick();
                                    Check(lib.Favorites.Count==0,"Remove missing favorite without a file");
                                    dialog.Close();
                                    return;
                                }
                                if(action=="Empty")
                                {
                                    Check(!Button(dialog,"Apply").Enabled && !Button(dialog,"Playlist").Enabled &&
                                        !Button(dialog,"Preview").Enabled,"Empty Favorites disables actions");
                                    dialog.Close();
                                    return;
                                }
                                var card=Button(dialog,"Card1");
                                card.PerformClick();
                                chosen=card.AccessibleName;
                                Button(dialog,action).PerformClick();
                                if(dialog.DialogResult!=DialogResult.OK) throw new InvalidOperationException("Action unavailable");
                            }
                            catch(Exception ex){error=ex; dialog.Close();}
                        }));
                    };
                    dialog.ShowDialog(owner);
                    if(error!=null) throw new InvalidOperationException("Gallery interaction failed",error);
                    if(action!="Empty" && action!="Missing")
                        Check(dialog.Chosen!=null && chosen=="Select "+dialog.Chosen.Title &&
                            dialog.ApplyChosen==(action=="Apply") &&
                            dialog.PlayChosen==(action=="Play"),"Reopen gallery and "+action);
                    if(action=="Play")
                    {
                        lib.Favorites.Clear();
                        lib.Favorites.Add(new string('f',64));
                    }
                }
                CheckHub(owner,lib,icon);
            }
        }

        static void CheckHub(Form owner,Library lib,Icon icon)
        {
            for(int index=0;index<30;index++)
            {
                var album=new Album{Name="Album "+index};
                if(index>0)album.Keys.Add(lib.Photos[index].Key);
                lib.Albums.Add(album);
            }
            foreach(var action in new[]{"Preview","Play","Manage","Empty"})
            using(var dialog=new GalleryForm(action=="Empty"?new Library():lib,icon){Opacity=0,ShowInTaskbar=false})
            {
                Exception error=null;
                dialog.Shown+=delegate {
                    dialog.BeginInvoke(new Action(delegate {
                        try
                        {
                            var list=(ListBox)dialog.Controls.Find("GalleryAlbums",true).Single();
                            if(action=="Empty")
                            {
                                Check(!list.Visible && !Button(dialog,"Apply").Enabled &&
                                    Button(dialog,"Manage").Text=="Create playlist","Empty hub offers playlist creation");
                                Check(Button(dialog,"Import").Visible,"Empty gallery allows direct file imports");
                                return;
                            }
                            if(action=="Preview")
                            {
                                Check(list.Items.Count==30 && !Button(dialog,"Play").Visible,"All 30 playlists appear in Gallery");
                                Button(dialog,"Recent").PerformClick();
                                Check(Button(dialog,"Card0").AccessibleName.EndsWith("#36"),"Recent collection shows the latest preview");
                                Button(dialog,"Imports").PerformClick();
                                Check(Button(dialog,"Card0").AccessibleName.EndsWith("#2") &&
                                    !Button(dialog,"Card1").Visible,"Imports contains only local photos");
                                Button(dialog,"All").PerformClick();
                                Check(Button(dialog,"Card1").Visible && lib.Favorites.Count==0,"All photos includes unsaved images");
                                list.SelectedIndex=0;
                                Check(!Button(dialog,"Play").Enabled && !Button(dialog,"Preview").Enabled,
                                    "Empty playlist disables unavailable actions");
                                dialog.Size=dialog.MinimumSize;
                            }
                            list.TopIndex=25;
                            list.SelectedIndex=29;
                            var card=Button(dialog,"Card0");
                            if(!card.AccessibleName.EndsWith("#29")) throw new Exception("Wrong album contents");
                            card.PerformClick();
                            if(action=="Manage")
                            {
                                Button(dialog,"AddPhotos").PerformClick();
                                Check(Button(dialog,"Confirm").Visible && !Button(dialog,"Confirm").Enabled &&
                                    !list.Visible,"Inline editor opens on the selected playlist");
                                Button(dialog,"Cancel").PerformClick();
                                Check(list.SelectedIndex==29 && list.Visible,"Cancel returns to the same album");
                            }
                            else Button(dialog,action).PerformClick();
                        }
                        catch(Exception ex){error=ex;}
                        finally{if(dialog.DialogResult==DialogResult.None)dialog.Close();}
                    }));
                };
                dialog.ShowDialog(owner);
                if(error!=null)throw new InvalidOperationException("Hub interaction failed",error);
                if(action!="Empty" && action!="Manage")Check(dialog.AlbumChosen=="Album 29" &&
                    dialog.PlayChosen==(action=="Play") && dialog.Chosen==lib.Photos[29],
                    "Gallery reopens and routes the selected playlist to "+action);
            }
        }
    }
}
