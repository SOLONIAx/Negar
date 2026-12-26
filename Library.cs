using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Serialization;

namespace Negar
{
    public enum Framing { Fill, Fit }
    public class Photo
    {
        public string Id {get;set;}
        public string Title {get;set;}
        public string Provider {get;set;}
        public string Page {get;set;}
        public string Url {get;set;}
        [XmlIgnore] public string File {get;set;}
        public string Theme {get;set;}
        public string Author {get;set;}
        public int Width {get;set;}
        public int Height {get;set;}
        public string Key {get;set;}
        public int CatalogVersion {get;set;}
    }

    public class Album
    {
        public string Name;
        public List<string> Keys = new List<string>();
        public override string ToString() { return Name; }
    }

    public class Library
    {
        public const string Neon="Neon", Moments="Moments";
        public static readonly string[] Sidebar={"Discover","Landscapes","City","Rain","Ocean","Night",Neon,Moments,"Favorites","Theme mix"};
        public static readonly string[] Themes = {"Discover","Landscapes","City","Rain","Ocean","Mountains","Forest","Night",Neon,Moments};
        public sealed class PhotoEdit
        {
            public string Key;
            public Adjustments Values;
        }
        public List<PhotoEdit> PhotoEdits=new List<PhotoEdit>();
        // Versions before 2.5 applied one edit globally. Import it only for the last preview.
        [XmlElement("Adjustments")] public Adjustments LegacyEdit;
        public bool ShouldSerializeLegacyEdit(){return false;}
        public Adjustments For(Photo p)
        {
            var edit=p==null?null:PhotoEdits.Find(x=>x.Key==p.Key);
            return edit==null?default(Adjustments):edit.Values;
        }
        [XmlIgnore] public Adjustments Adjustments
        {
            get{return For(Get(CurrentKey));}
            set
            {
                if(Get(CurrentKey)==null)return;
                PhotoEdits.RemoveAll(x=>x.Key==CurrentKey);
                if(!value.Equals(default(Adjustments)))PhotoEdits.Add(new PhotoEdit{Key=CurrentKey,Values=value.Clamped()});
            }
        }
        public static List<string> DefaultMix(){return new List<string>{"Landscapes","City","Rain"};}
        public void RestoreDefaults()
        {
            Running=false;LastTheme=null;DeadlineUtc=default(DateTime);
            Selection="Discover";Mix=DefaultMix();ManualPreview=CurrentKey!=null;
            Mode=Framing.Fill;Minutes=120;LocalOnly=false;
            PhotoEdits.Clear();
        }
        public string Selection = "Discover";
        // A 1.0 library omits this field and inherits the new default.
        public Framing Mode = Framing.Fill;
        public List<string> Mix = new List<string>();
        public string LastTheme;
        public string CurrentKey;
        public int Minutes = 120;
        public bool Running;
        public bool LocalOnly;
        public bool ManualPreview;
        public DateTime DeadlineUtc;
        public List<Photo> Photos = new List<Photo>();
        public List<string> Favorites = new List<string>();
        public List<Album> Albums = new List<Album>();
        public List<string> History = new List<string>();

        [XmlIgnore] public string Root;
        [XmlIgnore] public bool Recovered;
        public string[] Choices { get { return Themes.Concat(new[]{"Favorites","Theme mix"}).Concat(Albums.Select(a=>a.Name)).ToArray(); } }
        public string Images { get { return Path.Combine(Root,"Photos"); } }
        public Photo Get(string key) { return Photos.Find(p=>p.Key==key); }
        public List<string> SelectedKeys()
        {
            if (Selection=="Favorites") return Favorites;
            var a=Albums.Find(x=>x.Name==Selection);
            return a==null ? null : a.Keys;
        }

        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Library));
        public static Library Open(string root)
        {
            Directory.CreateDirectory(Path.Combine(root,"Photos"));
            bool damaged=false;
            foreach(string name in new[]{"Library.xml","Previous.xml"})
            {
                string path=Path.Combine(root,name);
                if (!File.Exists(path)) continue;
                try
                {
                    using(var reader=XmlReader.Create(path,new XmlReaderSettings{
                        DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16000000}))
                    {
                        Library lib=(Library)Serializer.Deserialize(reader);
                        lib.Root=root;
                        lib.Photos.RemoveAll(p=>p.Key==null || p.Key.Length!=64 || !p.Key.All(Uri.IsHexDigit));
                        foreach(Photo p in lib.Photos) p.File=Path.Combine(lib.Images,p.Key+".photo");
                        lib.Photos.RemoveAll(p=>!File.Exists(p.File));
                        lib.PhotoEdits.RemoveAll(e=>e==null || string.IsNullOrEmpty(e.Key));
                        foreach(var e in lib.PhotoEdits)e.Values=e.Values.Clamped();
                        if(!lib.LegacyEdit.Equals(default(Adjustments)) && lib.PhotoEdits.Count==0)
                            lib.Adjustments=lib.LegacyEdit;
                        lib.LegacyEdit=default(Adjustments);
                        // Never let a newly reserved theme shadow an older personal album.
                        foreach(string reserved in new[]{Neon,Moments})
                        foreach(var album in lib.Albums.Where(a=>string.Equals(a.Name,reserved,StringComparison.OrdinalIgnoreCase)))
                        {
                            string label=reserved+" (personal)";
                            int n=2;
                            while(lib.Albums.Any(a=>string.Equals(a.Name,label,StringComparison.OrdinalIgnoreCase)))
                                label=reserved+" (personal "+(n++)+")";
                            if(lib.Selection==album.Name)lib.Selection=label;
                            album.Name=label;
                        }
                        if(!lib.Choices.Contains(lib.Selection)) lib.Selection="Discover";
                        lib.Mix=lib.Mix.Where(t=>Themes.Skip(1).Contains(t)).Distinct().ToList();
                        if(lib.Mix.Count==0) lib.Mix.AddRange(new[]{"Landscapes","City","Rain"});
                        if(lib.Minutes<1 || lib.Minutes>10080) lib.Minutes=120;
                        if(damaged || name!="Library.xml") { lib.Running=false; lib.Recovered=true; }
                        return lib;
                    }
                }
                catch(Exception) { damaged=true; }
            }
            return new Library {Root=root,Recovered=damaged,Mix=DefaultMix()};
        }

        public void Save()
        {
            string file=Path.Combine(Root,"Library.xml"), temp=file+".tmp";
            using(var output=File.Create(temp)) Serializer.Serialize(output,this);
            if(File.Exists(file)) File.Replace(temp,file,Path.Combine(Root,"Previous.xml"));
            else File.Move(temp,file);
        }

        public void Remember(Photo p)
        {
            ManualPreview=false;
            CurrentKey=p.Key;
            History.Remove(p.Id);
            History.Insert(0,p.Id);
            if(History.Count>100) History.RemoveRange(100,History.Count-100);
        }

        public void Prune(long budget=250L*1024*1024)
        {
            var pinned=new HashSet<string>(Favorites.Concat(Albums.SelectMany(a=>a.Keys)));
            pinned.Add(CurrentKey);
            foreach(string id in History.Take(10))
            {
                var previous=Photos.Find(p=>p.Id==id);
                if(previous!=null) pinned.Add(previous.Key);
            }
            long used=0;
            foreach(var p in Photos.Where(x=>!pinned.Contains(x.Key)).OrderBy(x=>{
                int n=History.IndexOf(x.Id); return n<0 ? int.MaxValue : n;
            }).ToArray())
            {
                try
                {
                    var info=new FileInfo(p.File);
                    if(info.Exists && used+info.Length<=budget) {used+=info.Length;continue;}
                    info.Delete();
                    Photos.Remove(p);
                }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
    }

    internal static class Photos
    {
        const int Limit=24*1024*1024;
        static int U16(byte[] b,int at) { return (b[at]<<8)+b[at+1]; }
        static int U32(byte[] b,int at) { return (U16(b,at)<<16)+U16(b,at+2); }

        // Check dimensions before the native decoder allocates a pixel buffer.
        public static Size Inspect(byte[] b)
        {
            if(b==null || b.Length<32 || b.Length>Limit) throw new InvalidDataException();
            int w=0,h=0;
            if(U32(b,0)==unchecked((int)0x89504E47) && U32(b,4)==0x0d0a1a0a &&
                U32(b,8)==13 && U32(b,12)==0x49484452)
            {
                w=U32(b,16); h=U32(b,20);
                if(b[24]>8) throw new InvalidDataException();
            }
            else if(U16(b,0)==0xffd8)
            {
                int i=2;
                while(i+9<b.Length && b[i]==255)
                {
                    while(i<b.Length && b[i]==255) i++;
                    if(i+8>=b.Length) break;
                    int marker=b[i++],len=U16(b,i);
                    if(len<2 || i+len>b.Length || marker==218) break;
                    if(marker==192 || marker==193 || marker==194)
                    {
                        if(len<8 || b[i+2]!=8) break;
                        h=U16(b,i+3); w=U16(b,i+5); break;
                    }
                    i+=len;
                }
            }
            if(w<64 || h<64 || w>12000 || h>12000 || (long)w*h>36000000)
                throw new InvalidDataException("Unsupported image size or format.");
            return new Size(w,h);
        }

        public static Photo Import(string file,string folder)
        {
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>Limit) throw new InvalidDataException();
                var bytes=new BinaryReader(stream).ReadBytes((int)stream.Length);
                return Store(bytes,new Photo{Title=Path.GetFileNameWithoutExtension(file),Provider="Local photo"},folder);
            }
        }

        public static Photo Store(byte[] bytes,Photo p,string folder)
        {
            return StoreReviewed(bytes,p,folder,null);
        }

        internal static Photo StoreReviewed(byte[] bytes,Photo p,string folder,Action<Image> review)
        {
            Size size=Inspect(bytes);
            if(p.Url!=null && (Math.Max(size.Width,size.Height)<1600 || Math.Min(size.Width,size.Height)<900))
                throw new InvalidDataException();
            using(var hash=SHA256.Create()) p.Key=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
            p.Id=p.Id??p.Key;
            p.File=Path.Combine(folder,p.Key+".photo");
            using(var stream=new MemoryStream(bytes,false))
            using(var input=Image.FromStream(stream,false,true))
            {
                if(input.Size!=size || (input.RawFormat.Guid!=ImageFormat.Jpeg.Guid &&
                    input.RawFormat.Guid!=ImageFormat.Png.Guid)) throw new InvalidDataException();
                bool rotated=false;
                if(input.PropertyIdList.Contains(0x112))
                {
                    var value=input.GetPropertyItem(0x112).Value;
                    if(value.Length>=2)
                    {
                        int orientation=BitConverter.ToUInt16(value,0);
                        int[] rotations={0,0,4,2,6,5,1,7,3};
                        if(orientation>1 && orientation<9)
                        {
                            input.RotateFlip((RotateFlipType)rotations[orientation]);
                            rotated=true;
                        }
                    }
                }
                p.Width=input.Width; p.Height=input.Height;
                if(review!=null) review(input);
                // Keep validated originals intact. Normalize orientation and transparency
                // losslessly when needed. The shell receives only our own composed render.
                string temp=p.File+".tmp";
                try
                {
                    if(!rotated && input.RawFormat.Guid==ImageFormat.Jpeg.Guid)
                        File.WriteAllBytes(temp,bytes);
                    else using(var output=new Bitmap(p.Width,p.Height,PixelFormat.Format24bppRgb))
                    {
                        using(var g=Graphics.FromImage(output))
                        {
                            g.Clear(Color.FromArgb(19,23,30));
                            g.DrawImage(input,new Rectangle(0,0,p.Width,p.Height),0,0,p.Width,p.Height,GraphicsUnit.Pixel);
                        }
                        output.Save(temp,ImageFormat.Png);
                    }
                    if(File.Exists(p.File)) File.Replace(temp,p.File,null);
                    else File.Move(temp,p.File);
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
            }
            return p;
        }
    }
}
