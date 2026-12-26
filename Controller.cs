using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;

namespace Negar
{
    internal sealed class Controller : IDisposable
    {
        readonly Library lib;
        readonly Sources sources;
        readonly PhotoFeed feed;
        readonly bool offline;
        internal Func<bool> InternetAvailable;
        bool disconnected,checking;
        readonly Stopwatch networkClock=Stopwatch.StartNew();
        TimeSpan? firstMiss;
        // A provider error never says anything about the machine's connection.
        // Confirm a sustained outage across several Windows connectivity samples.
        internal void ObserveNetwork(bool reachable,TimeSpan now)
        {
            if(reachable)firstMiss=null;
            else if(!firstMiss.HasValue)firstMiss=now;
            bool lost=!reachable && now-firstMiss.Value>=TimeSpan.FromSeconds(15);
            if(disconnected==lost)return;
            disconnected=lost;
            if(lost)feed.Clear();
            else WarmFeed();
            if(Changed!=null)Changed();
        }

        public string Connection
        {
            get
            {
                if(LocalOnly)return "Offline mode";
                if(disconnected)return "You’re offline";
                return "";
            }
        }
        static bool Connected()
        {
            // Query Windows' existing connectivity assessment. Never ping a third-party host.
            object network=null;
            try
            {
                var type=Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
                network=Activator.CreateInstance(type);
                return (bool)type.InvokeMember("IsConnectedToInternet",BindingFlags.GetProperty,null,network,null);
            }
            catch(Exception){return System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();}
            finally{if(network!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(network);}
        }
        internal async void CheckNetwork()
        {
            if(checking || closed)return;
            checking=true;
            try
            {
                bool reachable=await Task.Run(InternetAvailable);
                if(!closed)ObserveNetwork(reachable,networkClock.Elapsed);
            }
            catch(System.Net.NetworkInformation.NetworkInformationException){ /* Retry on the next timer tick. */ }
            finally{checking=false;}
        }
        readonly Random random=new Random();
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly Action<string,string,Framing,Adjustments> setWallpaper;
        public Adjustments Adjustments {get{return lib.Adjustments;}}
        public Size PreviewSize {get;set;}
        public Framing Mode
        {
            get {return lib.Mode;}
            set
            {
                if(Busy || lib.Mode==value) return;
                lib.Mode=value;
                Publish(value==Framing.Fill ? "Fill covers the screen. Click Set wallpaper to reapply this photo."
                    : "Fit shows the whole photo. Click Set wallpaper to reapply it.");
            }
        }
        readonly Func<Size> requiredSize;
        Size required;
        readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer {Interval=5000};
        bool closed,managing;
        public event Action Changed;
        public Form Owner {get;set;}
        public bool LocalOnly {get{return lib.LocalOnly;}}
        public Photo[] Recent
        {
            get {return lib.History.Take(10).Select(id=>lib.Photos.Find(p=>p.Id==id))
                .Where(p=>p!=null && File.Exists(p.File)).ToArray();}
        }
        public Icon Icon {get; private set;}
        public Icon TrayIcon {get; private set;}
        public bool ChangingTheme {get;private set;}
        public string Heading {get{return lib.ManualPreview && !ChangingTheme ? "Photo preview" : Selection;}}
        public bool Busy {get; private set;}
        CancellationTokenSource previewSearch;
        Action pending;
        public bool CanBrowse {get{return !Busy || previewSearch!=null;}}
        // New navigation supersedes a pending preview. Never interrupt a desktop write.
        bool Supersede(Action action)
        {
            if(previewSearch==null)return false;
            pending=action;
            previewSearch.Cancel();
            return true;
        }
        public string Status {get; private set;}
        public Photo Current {get{return lib.Get(lib.CurrentKey);}}
        public bool Favorite {get{return Current!=null && lib.Favorites.Contains(Current.Key);}}
        public string[] Choices {get{return lib.Choices;}}
        public string Selection {get{return lib.Selection;}}
        public bool Running {get{return lib.Running;}}
        public DateTime Due {get{return lib.DeadlineUtc.ToLocalTime();}}
        public int Minutes
        {
            get{return lib.Minutes;}
            set
            {
                if(value<1 || value>10080) return;
                lib.Minutes=value;
                Schedule();
                Publish("Interval saved.");
            }
        }
        bool testStartup;
        void SetStartup(bool value)
        {
            if(offline)testStartup=value;
            else Desktop.Startup=value;
        }
        public bool Startup
        {
            get{return offline?testStartup:Desktop.Startup;}
            set
            {
                try {SetStartup(value); Publish(value?"Negar will open in the tray at sign-in.":"Sign-in startup is off.");}
                catch(Exception){Publish("Windows could not update startup. Check the app location and permissions.");}
            }
        }
        public Controller(Library library,Action<string,string,Framing,Adjustments> writer,bool offline=false,Func<Size> display=null)
        {
            requiredSize=display??Desktop.RequiredSize;
            PreviewSize=Desktop.TargetSize();
            sources=new Sources(offline);
            feed=new PhotoFeed(sources);
            this.offline=offline;
            disconnected=false;
            InternetAvailable=offline?(Func<bool>)(()=>false):Connected;
            lib=library;
            setWallpaper=writer;
            using(var data=typeof(Controller).Assembly.GetManifestResourceStream("Negar.ico"))
            {
                if(data==null)
                {
                    Icon=Icon.ExtractAssociatedIcon(typeof(Controller).Assembly.Location)??SystemIcons.Application;
                    TrayIcon=new Icon(Icon,SystemInformation.SmallIconSize);
                }
                else
                {
                    Icon=new Icon(data,SystemInformation.IconSize.Width,SystemInformation.IconSize.Height);
                    data.Position=0;
                    TrayIcon=new Icon(data,SystemInformation.SmallIconSize.Width,SystemInformation.SmallIconSize.Height);
                }
            }
            clock.Tick+=delegate {CheckNetwork();Tick();};
        }
        public void Initialize()
        {
            required=requiredSize();
            clock.Start();
            CheckNetwork();
            if(Current==null && Selection=="Discover" && lib.Photos.Count==0)
                Run(false,false,false,true);
            else if(Current==null && !Running) Next();
            else if(Current!=null && !lib.ManualPreview && lib.SelectedKeys()==null && Selection!="Discover")
            {
                // Older releases stored a guessed theme, including day scenes in Night.
                ChangingTheme=true;
                Run(false,false,false,false);
            }
            else
            {
                Publish(lib.Recovered?"Recovered the previous library. Rotation is paused.":
                    Running?"Automatic rotation is on.":"Preview only. Set this photo once or start rotation.");
                lib.Recovered=false;
                Tick();
                WarmFeed();
            }
        }
        internal void Tick()
        {
            if(Running && !Busy && !managing && DateTime.UtcNow>=lib.DeadlineUtc)
                Run(true,true,false,false);
        }
        void Schedule() {lib.DeadlineUtc=DateTime.UtcNow.AddMinutes(Minutes);}
        void Publish(string status,bool save=true)
        {
            if(closed) return;
            if(LocalOnly || lib.SelectedKeys()!=null || !feed.HasRequest(Selection,required))feed.Clear();
            Status=status;
            if(!Busy && Current!=null && !Fits(Current) && !status.Contains("unchanged"))
                Status="Preview only. This photo is smaller than "+Dimensions()+" and will never be enlarged.";
            if(save)
            {
                try {lib.Save();}
                catch(Exception) {Status="Could not save your library. Check free space and folder permissions.";}
            }
            if(Changed!=null) Changed();
        }
        public void Select(string choice)
        {
            if(managing || !Choices.Contains(choice) || Supersede(()=>Select(choice)) || Busy)return;
            if(choice=="Favorites") {Browse(true);return;}
            if(choice=="Theme mix") {Mix();return;}
            ChangingTheme=lib.Selection!=choice || lib.ManualPreview;
            lib.Selection=choice;
            Next();
        }
        public void Previous()
        {
            if(Supersede(Previous) || Busy)return;
            var history=Recent.ToList();
            if(history.Count<2){Publish("Your previous photos will appear here as you browse.",false);return;}
            lib.ManualPreview=true;
            lib.CurrentKey=history[(history.IndexOf(Current)+1)%history.Count].Key;
            Publish("From your recent photos. Set wallpaper to use it now.");
        }
        public void Preview(Photo photo)
        {
            if(Busy || managing || photo==null) return;
            if(!File.Exists(photo.File)){Publish("Photo unavailable. Try another image.",false);return;}
            lib.Remember(photo);
            lib.ManualPreview=true;
            Publish("Preview only. Set wallpaper to apply this photo.");
        }
        public void Settings(){OpenSettings(false);}
        public void CustomInterval(){OpenSettings(true);}
        void OpenSettings(bool focusInterval)
        {
            if(Supersede(()=>OpenSettings(focusInterval)) || Busy || managing)return;
            managing=true;
            try
            {
                using(var dialog=new SettingsForm(this))
                {
                    if(focusInterval)dialog.Shown+=delegate{dialog.FocusInterval();};
                    if(dialog.ShowDialog(Owner)!=DialogResult.OK) return;
                    if(dialog.Startup!=Startup)
                    {
                        try {SetStartup(dialog.Startup);}
                        catch(Exception ex){Publish("Could not save sign-in preference. "+ex.Message,false);return;}
                    }
                    bool changed=lib.Mode!=dialog.Mode || !lib.Adjustments.Equals(dialog.Adjustments);
                    if(dialog.RestoreRequested){feed.Clear();lib.RestoreDefaults();}
                    lib.Adjustments=dialog.Adjustments;
                    lib.Mode=dialog.Mode;
                    lib.LocalOnly=dialog.LocalOnly;
                    if(lib.Minutes!=dialog.Minutes){lib.Minutes=dialog.Minutes;Schedule();}
                    Publish(dialog.RestoreRequested?"Defaults restored. Rotation is paused.":changed?"Saved. Choose Set wallpaper to apply to this photo now.":"Settings saved.");
                    WarmFeed();
                }
            }
            finally {managing=false;}
        }
        public void Gallery(){Browse(false);}
        public void ShowRecent(){Browse(false,true);}
        void Browse(bool favorites,bool recent=false)
        {
            if(Supersede(()=>Browse(favorites,recent)) || Busy || managing)return;
            bool apply=false,play=false;
            string album=null;
            managing=true;
            try
            {
                using(var dialog=new GalleryForm(lib,Icon,favorites))
                {
                    if(recent) dialog.OpenRecent();
                    dialog.ShowDialog(Owner);
                    album=dialog.AlbumChosen;
                    if(dialog.Chosen!=null)
                    {
                        lib.Remember(dialog.Chosen);
                        apply=dialog.ApplyChosen;
                        if(favorites && Favorite) lib.Selection="Favorites";
                        else if(album!=null) lib.Selection=album;
                        else lib.ManualPreview=true;
                    }
                    play=dialog.PlayChosen && (favorites || album!=null);
                    var members=lib.SelectedKeys();
                    if(members!=null && members.Count==0)lib.Running=false;
                    if(members!=null && !members.Contains(lib.CurrentKey))lib.ManualPreview=true;
                    lib.Prune();
                    Publish(dialog.Chosen==null?"Gallery saved.":"Previewing a saved photo. Set wallpaper to use it now.");
                }
            }
            finally {managing=false;}
            if(play) PlayCollection();
            else if(apply) Apply();
        }
        void PlayCollection()
        {
            var members=lib.SelectedKeys();
            if(members==null || members.Count==0){Publish("Add photos before starting this collection.");return;}
            played.Clear();
            Run(Current==null || !members.Contains(Current.Key) || !Fits(Current),true,true,false);
        }
        public void Mix()
        {
            if(Supersede(Mix) || Busy || managing)return;
            managing=true;
            try
            {
                using(var dialog=new MixForm(lib.Mix,Icon))
                {
                    if(dialog.ShowDialog(Owner)!=DialogResult.OK) return;
                    feed.Clear();
                    lib.Mix=dialog.Selected;
                    ChangingTheme=true;
                    lib.Selection="Theme mix";
                    Next();
                }
            }
            finally {managing=false;}
        }
        public void Next() {Run(true,false,false,false);}
        public void Apply() {if(Current!=null) Run(false,true,false,false);}
        public void NextOnDesktop() {Run(true,true,false,false);}
        public void ToggleRun()
        {
            if(Running)
            {
                lib.Running=false;
                Publish("Rotation paused. Your current desktop stays in place.");
            }
            else if(!Busy)
            {
                var members=lib.SelectedKeys();
                Run(Current==null || (members!=null ? !members.Contains(Current.Key) : lib.ManualPreview),true,true,false);
            }
        }
        public void ToggleFavorite()
        {
            if(Busy || Current==null) return;
            bool remove=Favorite;
            if(remove) lib.Favorites.Remove(Current.Key); else lib.Favorites.Add(Current.Key);
            if(remove && Selection=="Favorites")
            {
                lib.CurrentKey=null;
                Next();
            }
            else Publish(remove?"Removed from Favorites.":"Saved to Favorites.");
        }
        public void OpenPage()
        {
            if(Current==null || string.IsNullOrEmpty(Current.Page) || !Sources.IsTrustedPage(Current.Page)) return;
            try {Process.Start(new ProcessStartInfo(Current.Page){UseShellExecute=true});}
            catch(Exception){Publish("Could not open your browser.",false);}
        }
        public void AddToPlaylist()
        {
            if(Busy || managing || Current==null)return;
            managing=true;
            try
            {
                var album=PlaylistForm.Pick(Owner,lib,Current);
                if(album!=null)Publish("Added to "+album.Name+".");
            }
            finally{managing=false;}
        }

        // Higher scores favor a near-native aspect ratio, then adequate resolution.
        internal static double Score(Photo p,Size target)
        {
            double ratio=(double)p.Width*target.Height/(target.Width*(double)p.Height);
            double density=Math.Min((double)p.Width/target.Width,(double)p.Height/target.Height);
            // Fraction of the original frame retained by the centered crop.
            return 12*Math.Min(ratio,1/ratio)+2*Math.Min(1,density)+0.18*Math.Min(2,density);
        }

        Photo Register(Photo p)
        {
            var existing=lib.Get(p.Key);
            if(existing!=null) return existing;
            lib.Photos.Add(p);
            return p;
        }
        async Task<Photo> Starter(string key)
        {
            bool city=key=="city", night=key=="night";
            var found=lib.Photos.Find(x=>x.Id==BundledId(key) && File.Exists(x.File));
            if(found!=null) return found;
            var p=new Photo{Id="starter-"+key,Provider="Wikimedia Commons",Theme=night?"Night":city?"City":"Landscapes",
                Title=night?"Aurora over Iceland":city?"Hong Kong during a typhoon":"Mountain lake at sunset, Colorado",Author=night?"Sean O Riordan · CC0":city?"Wilfredor":"420 Photography",
                Page="https://commons.wikimedia.org/wiki/File:"+(night?"Aurora_Iceland.jpg":city?"Hong_Kong_skyscrapers_in_a_night_of_typhoon.jpg":"Mountain_Lake_Sunset.jpg")};
            if(BundledId(key)!=p.Id)p=Sources.CatalogPhoto(BundledId(key));
            if(key.StartsWith("neon",StringComparison.Ordinal))
            {
                p.Provider="Negar";
                p.Author="Original artwork";
                p.Theme=Library.Neon;
                p.Title=key=="neon0"?"Midnight overpass":key=="neon1"?"Last train across the lake":"Moon gate";
                p.Page=null;
            }
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(key+".jpg"))
            {
                if(src==null) return null;
                using(var ms=new MemoryStream())
                {
                    src.CopyTo(ms);
                    var screens=Screens();
                    PhotoReview review=null;
                    var item=Register(await Task.Run(()=>Photos.StoreReviewed(ms.ToArray(),p,lib.Images,image=>{
                        review=PhotoReview.Analyze(image,screens,Mode);
                    })));
                    reviews[item.Key]=review;
                    return item;
                }
            }
        }

        internal static readonly string[] Bundled=new[]{"sun","city","night","camera","car","neon0","neon1","neon2"}
            .Concat(typeof(Controller).Assembly.GetManifestResourceNames()
                .Where(n=>n.EndsWith(".jpg") && (n.StartsWith("wm-") || n.StartsWith("nasa-")))
                .Select(n=>Path.GetFileNameWithoutExtension(n))).ToArray();
        internal static string BundledId(string key)
        {
            if(key.StartsWith("wm-") || key.StartsWith("nasa-"))return key;
            return key=="camera"?"wm-61820973":key=="car"?"wm-61872917":"starter-"+key;
        }

        bool Fits(Photo p) { return p!=null && Desktop.Qualifies(new Size(p.Width,p.Height),required); }
        string Dimensions(){return required.Width+" × "+required.Height;}
        string NoMatch(){return "Wallpaper unchanged. No new photo meets the "+Dimensions()+" minimum.";}
        static bool Matches(Photo p,string theme)
        {
            if(p==null)return false;
            switch(p.Id)
            {
                case "starter-sun":return theme=="Discover" || theme=="Landscapes" || theme=="Mountains";
                case "starter-city":return theme=="Discover" || theme=="City";
                case "starter-night":return theme=="Discover" || theme=="Night";
                default:return Sources.Matches(p,theme);
            }
        }

        // Re-evaluate the exact crop whenever the display layout or framing changes.
        readonly Dictionary<string,PhotoReview> reviews=new Dictionary<string,PhotoReview>();
        string layout;
        Size[] Screens()
        {
            var screens=Desktop.DisplaySizes();
            var stamp=Mode+"-"+string.Join(",",screens.Select(d=>d.ToString()));
            if(layout!=stamp || reviews.Count>256){layout=stamp;reviews.Clear();}
            return screens;
        }
        async Task<PhotoReview> Review(Photo p,Size[] screens,string theme)
        {
            if(!Fits(p) || !Matches(p,theme) || !File.Exists(p.File)) return null;
            PhotoReview review;
            if(!reviews.TryGetValue(p.Key,out review))
            {
                try
                {
                    review=await Task.Run(delegate {
                        using(var image=Image.FromFile(p.File)) return PhotoReview.Analyze(image,screens,Mode);
                    });
                    reviews[p.Key]=review;
                }
                catch(IOException){return null;}
                catch(ArgumentException){return null;}
                catch(OutOfMemoryException){return null;} // GDI+ reports invalid images this way.
            }
            return Desktop.Qualifies(review.Pixels,required) && (theme!="Night" || review.Night) ? review : null;
        }
        async Task<bool> Restorable(Photo p)
        {
            var screens=Screens();
            string theme=Selection=="Theme mix"?lib.Mix.FirstOrDefault(t=>Matches(p,t)):Selection;
            return theme!=null && await Review(p,screens,theme)!=null;
        }

        sealed class Ranking
        {
            internal Photo Best;
            internal double Score;
            internal void Consider(Photo p,PhotoReview review,Size[] screens)
            {
                if(review==null)return;
                double score=screens.Average(d=>Controller.Score(p,d))+4*review.Quiet;
                if(Best==null || score>Score){Best=p;Score=score;}
            }
        }

        readonly HashSet<string> played=new HashSet<string>();
        string collection;
        Photo Shuffle(List<string> keys)
        {
            if(collection!=Selection) {collection=Selection;played.Clear();}
            if(Current!=null && keys.Contains(Current.Key)) played.Add(Current.Key);
            var choices=keys.Select(k=>lib.Get(k)).Where(p=>Fits(p) && File.Exists(p.File)).ToArray();
            if(choices.Length<2) return choices.FirstOrDefault();
            var fresh=choices.Where(p=>!played.Contains(p.Key)).ToArray();
            if(fresh.Length==0)
            {
                played.Clear();
                fresh=choices.Where(p=>p!=Current).ToArray();
            }
            var chosen=fresh[random.Next(fresh.Length)];
            played.Add(chosen.Key);
            return chosen;
        }

        bool Online {get{return !offline && !LocalOnly && !disconnected;}}
        readonly Queue<string> searched=new Queue<string>();
        string[] NextThemes()
        {
            if(Selection=="Theme mix")
                return lib.Mix.OrderBy(t=>t==lib.LastTheme).ThenBy(t=>random.Next()).ToArray();
            if(Selection!="Discover" || !Online)return new[]{Selection};
            var recent=lib.History.Select(id=>lib.Photos.Find(p=>p.Id==id)).Where(p=>p!=null).ToList();
            var theme=Library.Themes.Where(t=>t!="Discover" && t!="Mountains" && t!="Forest")
                .OrderBy(t=>searched.Contains(t))
                .ThenByDescending(t=>{int i=recent.FindIndex(p=>Matches(p,t));return i<0?int.MaxValue:i;})
                .ThenBy(t=>random.Next()).First();
            return new[]{theme,"Discover"};
        }

        void WarmFeed()
        {
            if(!Busy && !closed && Online && Current!=null && !lib.ManualPreview && lib.SelectedKeys()==null &&
                (Running || (Owner!=null && Owner.Visible)) && !feed.HasRequest(Selection,required))
                PrepareOnline(NextThemes()[0]);
        }
        void PrepareOnline(string theme)
        {
            if(!Online || closed || lib.SelectedKeys()!=null)return;
            var excluded=lib.Photos.Where(p=>Fits(p) && File.Exists(p.File)).Select(p=>p.Id)
                .Concat(lib.History).Concat(Bundled.Where(k=>!k.StartsWith("wm-") || required.Width<=1920 && required.Height<=1080 ||
                    Sources.Matches(new Photo{Id=k},Library.Moments)).Select(BundledId));
            if(Selection=="Discover" && !feed.HasRequest(Selection,required))
            {
                // A theme with no suitable results must not monopolize future searches.
                searched.Enqueue(theme);
                if(searched.Count>5)searched.Dequeue();
            }
            feed.Start(Selection,theme,required,excluded);
        }

        async Task<Photo> TakeOnline(string theme,Size[] screens,bool wait,CancellationToken cancel)
        {
            if(!Online || feed.Theme!=theme)return null;
            var download=await feed.Take(wait,cancel);
            if(download==null || !Online)return null;
            try
            {
                var candidate=download.Photo;
                PhotoReview review=null;
                var stored=await Task.Run(()=>Photos.StoreReviewed(download.Bytes,candidate,lib.Images,image=>{
                    if(!Desktop.Qualifies(image.Size,required))throw new InvalidDataException();
                    review=PhotoReview.Analyze(image,screens,Mode);
                    if(theme=="Night" && !review.Night)throw new InvalidDataException();
                }));
                if(closed)return null;
                var photo=Register(stored);
                reviews[photo.Key]=review;
                cancel.ThrowIfCancellationRequested();
                if(photo==Current || lib.History.Contains(photo.Id) || !Matches(photo,theme))return null;
                return photo;
            }
            catch(OperationCanceledException){throw;}
            catch(Exception ex){Debug.WriteLine("Photo rejected: "+ex.Message);return null;}
        }

        string message;
        async Task<Photo> FindPhoto(CancellationToken token)
        {
            var keys=lib.SelectedKeys();
            if(keys!=null)
            {
                var member=Shuffle(keys);
                if(member==null) message=keys.Count>0?NoMatch():Selection=="Favorites"?"Use the heart on a photo to save it here.":"This playlist is empty. Add photos in Gallery.";
                else if(member==Current) message="Only one photo is available in this collection.";
                return member;
            }
            var screens=Screens();
            var themes=NextThemes();
            if(Online && feed.HasRequest(Selection,required) &&
                (Selection=="Discover" || themes.Contains(feed.Theme)))
                themes=new[]{feed.Theme}.Concat(themes.Where(t=>t!=feed.Theme)).ToArray();
            var theme=themes[0];
            PrepareOnline(theme);
            var fresh=await TakeOnline(theme,screens,false,token);
            token.ThrowIfCancellationRequested();
            if(fresh!=null && reviews[fresh.Key].Quiet>=0.76){lib.LastTheme=theme;return fresh;}
            // Populate the built-in playlist on demand, even without network access.
            if(theme==Library.Neon)
                foreach(string key in new[]{"neon0","neon1","neon2"})
                {
                    token.ThrowIfCancellationRequested();
                    await Starter(key);
                }
            var ranking=new Ranking();
            if(fresh!=null)ranking.Consider(fresh,reviews[fresh.Key],screens);
            var pool=lib.Photos.Where(p=>Fits(p) && p!=Current && p!=fresh && File.Exists(p.File)).ToArray();
            foreach(var p in pool.Where(p=>Matches(p,theme) && !lib.History.Contains(p.Id))
                .OrderByDescending(p=>screens.Average(d=>Score(p,d))).Take(4))
            {
                token.ThrowIfCancellationRequested();
                ranking.Consider(p,await Review(p,screens,theme),screens);
            }

            // Keep local choices responsive while a new online picture is in flight.
            if(ranking.Best!=null){lib.LastTheme=theme;return ranking.Best;}
            foreach(string key in Bundled)
            {
                token.ThrowIfCancellationRequested();
                var id=BundledId(key);
                if(lib.History.Contains(id) || !Matches(new Photo{Id=id},theme))continue;
                var item=await Starter(key);
                if(item!=null && item!=Current && await Review(item,screens,theme)!=null)
                {lib.LastTheme=theme;return item;}
            }
            lib.LastTheme=theme;
            // Keep browsing responsive if another eligible local photo can be shown now.
            bool noLocal=!pool.Any(p=>themes.Any(t=>Matches(p,t)));
            fresh=await TakeOnline(theme,screens,noLocal,token);
            token.ThrowIfCancellationRequested();
            if(fresh!=null)return fresh;

            // The offline choices have explicit subjects. Never substitute a different theme.
            foreach(var requested in themes)
            {
                token.ThrowIfCancellationRequested();
                lib.LastTheme=requested;
                foreach(string key in Bundled)
                {
                    var stub=new Photo{Id=BundledId(key)};
                    if(!Matches(stub,requested) || lib.History.Contains(stub.Id))continue;
                    var item=await Starter(key);
                    if(item!=null && item!=Current && await Review(item,screens,requested)!=null)return item;
                }
            }
            foreach(var requested in themes)
            {
                lib.LastTheme=requested;
                var older=pool.Where(p=>Matches(p,requested))
                    .OrderByDescending(p=>lib.History.Contains(p.Id)?lib.History.IndexOf(p.Id):int.MaxValue);
                foreach(var p in older.Take(8))
                {
                    token.ThrowIfCancellationRequested();
                    if(await Review(p,screens,requested)!=null)return p;
                }
            }
            message="Wallpaper unchanged. No new "+Selection+" photo fits "+Dimensions()+" right now.";
            return null;
        }

        async void Run(bool advance,bool apply,bool start,bool welcome)
        {
            if(Busy || closed) return;
            bool automatic=advance && apply && Running && !start;
            if(advance && !apply)previewSearch=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var token=previewSearch!=null?previewSearch.Token:stop.Token;
            Busy=true;
            message=null;
            Publish(welcome?"Opening your gallery…":advance?"Finding a photo for your display…":"Preparing your desktop…",false);
            string result="Preview only. Set this photo once or start rotation.";
            try
            {
                required=await Task.Run(requiredSize);
                if(closed) return;
                token.ThrowIfCancellationRequested();
                if(!advance && !apply && !welcome && !await Restorable(Current))advance=true;
                var photo=welcome?await Starter("sun"):advance?await FindPhoto(token):Current;
                if(welcome && !Fits(photo)) photo=await FindPhoto(token);
                if(closed) return;
                token.ThrowIfCancellationRequested();
                if(photo==null)
                {
                    if(lib.SelectedKeys()!=null || ChangingTheme || (Current!=null && !lib.ManualPreview && !await Restorable(Current)))
                    {
                        lib.CurrentKey=null;
                        lib.ManualPreview=false;
                    }
                    if(Running && lib.SelectedKeys()!=null && lib.SelectedKeys().Count==0) lib.Running=false;
                    result=message??"No image available.";
                    return;
                }
                if(!Fits(photo)){result=NoMatch();return;}
                bool same=photo==Current;
                if(advance || start || welcome) lib.Remember(photo);
                if(apply && (!automatic || Running))
                {
                    if(!(automatic && same && message!=null))
                    {
                        var colors=lib.For(photo);
                        Publish("Fitting the photo to your displays…",false);
                        await Task.Run(delegate
                        {
                            using(var actual=Image.FromFile(photo.File))
                                if(!Desktop.Qualifies(actual.Size,required)) throw new InvalidDataException();
                            if(!closed) setWallpaper(photo.File,Path.Combine(lib.Root,"Displays"),Mode,colors);
                        });
                    }
                    if(start) lib.Running=true;
                    Schedule();
                    result=message??(Running?"Wallpaper set. Rotation is on.":"Wallpaper set.");
                }
                else result=message??(Running?"Preview only. Your rotation continues.":"Preview only. Set this photo once or start rotation.");
                lib.Prune();
            }
            catch(OperationCanceledException)
            {
                if(ChangingTheme && Current!=null)lib.ManualPreview=true;
                result="Preview canceled.";
            }
            catch(InvalidDataException)
            {
                result="Wallpaper unchanged. The photo must cover every display at native resolution.";
            }
            catch(Exception)
            {
                result=apply?"Could not update the desktop. Check your display and Windows settings.":"Could not open this photo. Try the next one.";
            }
            finally
            {
                if(Running && lib.DeadlineUtc<=DateTime.UtcNow) Schedule();
                if(previewSearch!=null){previewSearch.Dispose();previewSearch=null;}
                var nextAction=pending;pending=null;
                ChangingTheme=false;
                Busy=false;
                if(lib.Recovered) { result="Recovered library settings. Rotation paused for safety.";lib.Recovered=false; }
                Publish(result);
                if(!closed && nextAction!=null)nextAction();
                else WarmFeed();
            }
        }
        public void Dispose()
        {
            closed=true;
            clock.Dispose();
            stop.Cancel();
            feed.Dispose();
            sources.Dispose();
            PreviewCache.Clear();
            TrayIcon.Dispose();
            Icon.Dispose();
        }
    }
}
