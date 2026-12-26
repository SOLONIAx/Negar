using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Negar
{
    internal sealed class Sources : IDisposable
    {
        const int ImageLimit=24*1024*1024;
        const int JsonLimit=512*1024;
        readonly HttpClient client;
        readonly Dictionary<string,DateTime> cooldown=new Dictionary<string,DateTime>();
        readonly bool offline;
        public Sources(bool offline=false)
        {
            this.offline=offline;
            // The inbox compiler can otherwise select a legacy .NET TLS default.
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false});
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Negar/2.6 (desktop photo viewer; Windows)");
        }
        public void Dispose() { client.Dispose(); }

        static Uri Https(string url)
        {
            Uri u;
            if(string.IsNullOrEmpty(url) || url.Length>2048 || url.IndexOfAny(new[]{'\\','"','\r','\n','\t',' '})>=0 ||
               !Uri.TryCreate(url,UriKind.Absolute,out u) || u.Scheme!="https" || !u.IsDefaultPort ||
               u.Query!="" || u.Fragment!="" || u.UserInfo!="") return null;
            return u;
        }
        public static bool IsTrustedPage(string url)
        {
            Uri u=Https(url);
            if(u==null) return false;
            switch(u.Host) {
                case "commons.wikimedia.org": return Regex.IsMatch(u.AbsolutePath,@"^/wiki/File:[^/]+\.jpe?g$",RegexOptions.IgnoreCase);
                case "images.nasa.gov": return Regex.IsMatch(u.AbsolutePath,@"^/details-iss[0-9]+e[0-9]+$");
                case "wallhaven.cc": return Regex.IsMatch(u.AbsolutePath,@"^/w/[a-z0-9]{6}$");
                default:return false;
            }
        }
        static bool ImageUri(Uri u)
        {
            if(u==null) return false;
            switch(u.Host) {
                case "upload.wikimedia.org": return Regex.IsMatch(u.AbsolutePath,@"^/wikipedia/commons/[a-f0-9]/[a-f0-9]{2}/[^/]+\.jpe?g$",RegexOptions.IgnoreCase);
                case "thumb.wikimedia.org": return Regex.IsMatch(u.AbsolutePath,@"^/wikipedia/commons/thumb/[a-f0-9]/[a-f0-9]{2}/[^/]+/3840px-[^/]+\.jpe?g$",RegexOptions.IgnoreCase);
                case "images-assets.nasa.gov": return Regex.IsMatch(u.AbsolutePath,@"^/image/(iss[0-9]+e[0-9]+)/\1~(orig|large)\.jpg$");
                case "w.wallhaven.cc": return Regex.IsMatch(u.AbsolutePath,@"^/full/[a-z0-9]{2}/wallhaven-[a-z0-9]{6}\.jpg$");
                default:return false;
            }
        }

        bool Available(string host)
        {
            DateTime until;
            lock(cooldown) return !cooldown.TryGetValue(host,out until) || DateTime.UtcNow>=until;
        }
        void Pause(string host,double seconds)
        {
            lock(cooldown) cooldown[host]=DateTime.UtcNow.AddSeconds(seconds);
        }
        async Task<byte[]> Get(Uri uri,bool picture,CancellationToken cancel)
        {
            if(!Available(uri.Host)) throw new IOException("Provider is cooling down.");
            int limit=picture ? ImageLimit : JsonLimit;
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timeout.CancelAfter(picture ? 20000 : 3500);
                CancellationToken token=timeout.Token;
                using(var reply=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false))
                using(token.Register(reply.Dispose))
                {
                    if((int)reply.StatusCode==429 || (int)reply.StatusCode==503)
                    {
                        var r=reply.Headers.RetryAfter;
                        var wait=r==null ? null : r.Delta ?? (r.Date-DateTimeOffset.UtcNow);
                        Pause(uri.Host,Math.Max(120,Math.Min(86400,wait.GetValueOrDefault().TotalSeconds)));
                    }
                    var headers=reply.Content.Headers;
                    // A missing file is local to this URL. Only 429/503 above
                    // suspend further requests to the entire provider host.
                    if(reply.StatusCode!=HttpStatusCode.OK)
                        throw new InvalidDataException("Photo service returned HTTP "+(int)reply.StatusCode+".");
                    if(headers.ContentLength>limit ||
                       headers.ContentType==null || !string.Equals(headers.ContentType.MediaType,
                         picture?"image/jpeg":"application/json",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Photo service returned an unexpected response.");
                    using(var input=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new MemoryStream((int)(headers.ContentLength??65536)))
                    {
                        var block=new byte[32768];
                        int n;
                        while((n=await input.ReadAsync(block,0,block.Length,token).ConfigureAwait(false))!=0)
                        {
                            if(output.Length+n>limit) throw new InvalidDataException("Response too large.");
                            output.Write(block,0,n);
                        }
                        token.ThrowIfCancellationRequested();
                        if(headers.ContentLength.HasValue && output.Length!=headers.ContentLength.Value)
                            throw new EndOfStreamException();
                        return output.ToArray();
                    }
                }
            }
        }
        public async Task<byte[]> DownloadAsync(Photo p,CancellationToken cancel)
        {
            Uri u=Https(p.Url);
            if(!ImageUri(u)) throw new InvalidDataException("Unsupported photo URL.");
            if(offline) throw new IOException("Offline");
            if(u.Host=="w.wallhaven.cc")
            {
                try {await VerifyTags(p,cancel).ConfigureAwait(false);}
                catch(InvalidDataException){throw;}
                catch(Exception){cancel.ThrowIfCancellationRequested();if(Available("wallhaven.cc"))Pause("wallhaven.cc",120);throw;}
            }
            try { return await Get(u,true,cancel).ConfigureAwait(false); }
            catch(InvalidDataException) { throw; }
            catch(Exception)
            {
                cancel.ThrowIfCancellationRequested();
                if(Available(u.Host)) Pause(u.Host,5);
                throw new IOException("Could not retrieve this photo.");
            }
        }

        static readonly Dictionary<string,string> CatalogThemes=IndexThemes();
        static Dictionary<string,string> IndexThemes()
        {
            var result=new Dictionary<string,string>();
            foreach(string line in Catalog.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries))
            {
                var r=line.Split('|');
                result.Add((r[7]=="N"?"nasa-":"wm-")+r[4],r[0]);
            }
            return result;
        }

        // Metadata only. Check the current rating, path, size and scenery tags
        // again before fetching any originals from this finite collection.
        static readonly string[] NeonScenes={
            "p8j29p|3840|2160|Afterglow skyline",
            "gwdvxq|3840|2160|Waterside district",
            "eolmrl|3840|2160|Snowbound river",
            "6k2ogx|3840|2160|City of tomorrow",
            "v98r8l|4500|2282|Cloud towers",
            "9ozyek|3840|2160|Lantern path",
            "jedrqw|3840|2160|Waterfront at dusk",
            "ogjwvl|3840|2160|City reflections",
            "wy1lyr|3840|2160|Orbital sunset",
            "96zpv1|3840|2160|Sky traffic",
            "k8rvy7|3840|2160|Coastal flight",
            "j53zxy|3840|2160|Beyond the valley",
            "e76ge8|5120|2880|The old realm"
        };
        static bool Includes(string theme,string kind)
        {
            return theme==kind || (theme=="Discover" && Array.IndexOf(Library.Themes,kind)>=0) ||
                (theme=="Landscapes" && (kind=="Mountains" || kind=="Forest"));
        }
        internal static bool Matches(Photo p,string theme)
        {
            if(p==null || string.IsNullOrEmpty(p.Id)) return false;
            if(theme=="Discover" && Matches(p,Library.Neon))return true;
            if(theme==Library.Neon)
            {
                if(p.Id=="starter-neon0" || p.Id=="starter-neon1" || p.Id=="starter-neon2")return true;
                return p.Provider=="Wallhaven" && p.Theme==theme && p.Id.StartsWith("wh-",StringComparison.Ordinal) &&
                    (p.CatalogVersion==26 || (p.CatalogVersion==23 && Array.Exists(NeonScenes,row=>"wh-"+row.Substring(0,6)==p.Id)));
            }
            string current;
            if(CatalogThemes.TryGetValue(p.Id,out current))
                return Includes(theme,current);
            return p.Provider=="Wallhaven" && p.CatalogVersion==21 && p.Id.StartsWith("wh-",StringComparison.Ordinal)
                && Includes(theme,p.Theme);
        }

        // Search results can satisfy only part of the query. Verify the selected
        // file's tags before spending bandwidth on the full-resolution photo.
        sealed class Tag { public string name {get;set;} }
        sealed class Detail { public Entry data {get;set;} }
        internal static bool AcceptTags(string theme,HashSet<string> tags)
        {
            if(theme==Library.Neon)
                return tags.Overlaps(new[]{"cyberpunk","video games","video game art","anime games","anime scenery"}) &&
                    tags.Overlaps(new[]{"cityscape","landscape","scenery","futuristic city","video game landscape"}) &&
                    !tags.Overlaps(new[]{"gore","blood","weapon","nudity","people","women","men","girls","children",
                        "portrait","anime girls","anime boys","video game characters","AI art","AI generated","watermarked"});
            if(!tags.Contains("photography") || tags.Overlaps(new[]{"artwork","illustration","digital art",
               "people","men","women","children","portrait","gore","AI art","AI generated","anime","render","3D"})) return false;
            switch(theme)
            {
                case Library.Moments:
                    return tags.Overlaps(new[]{"car","cars","vintage car","classic car","bicycle","bicycles","coffee",
                        "camera","cameras","still life","headphones","guitar","books","sneakers","motorcycle",
                        "typewriter","coffee cup","tea","vinyl","turntable","food","watches"}) &&
                        !tags.Overlaps(new[]{"landscape","nature","cityscape","weapons","weapon","accident","military","racing game","video games","watermark"});
                case "Night": return tags.Contains("night") && !tags.Overlaps(new[]{"sunset","dusk","twilight",
                    "sunrise","dawn","daylight","blue hour","explosion","rocket","SpaceX","fireworks"});
                case "Rain": return tags.Contains("rain") || tags.Contains("raindrops");
                case "Ocean": return tags.Contains("ocean") || tags.Contains("sea");
                case "City": return tags.Contains("cityscape");
                case "Landscapes": return tags.Contains("landscape") && !tags.Contains("macro");
                case "Mountains": return tags.Contains("mountains");
                case "Forest": return tags.Contains("forest") && !tags.Contains("macro");
                case "Discover": return tags.Contains("nature");
                default: return false;
            }
        }
        async Task VerifyTags(Photo p,CancellationToken cancel)
        {
            if(!Regex.IsMatch(p.Id??"","^wh-[a-z0-9]{6}$")) throw new InvalidDataException("Bad photo ID.");
            var uri=new Uri("https://wallhaven.cc/api/v1/w/"+p.Id.Substring(3));
            byte[] data=await Get(uri,false,cancel).ConfigureAwait(false);
            var result=new JavaScriptSerializer {MaxJsonLength=JsonLimit,RecursionLimit=10}
                .Deserialize<Detail>(Encoding.UTF8.GetString(data));
            var item=result.data;
            if(item==null || "wh-"+item.id!=p.Id || item.path!=p.Url ||
               (item.category!="general" && !(p.Theme==Library.Neon && item.category=="anime")) ||
               item.file_size<1 || item.file_size>ImageLimit ||
               item.purity!="sfw" || item.tags==null) throw new InvalidDataException("Unverified photo.");
            var tags=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var tag in item.tags) if(tag!=null && tag.name!=null) tags.Add(tag.name.Trim());
            if(!AcceptTags(p.Theme,tags)) throw new InvalidDataException("Photo does not match the selected theme.");
            p.CatalogVersion=p.Theme==Library.Neon?26:21;
        }

        sealed class Result { public Entry[] data {get;set;} }
        sealed class Entry
        {
            public string id {get;set;}
            public string purity {get;set;}
            public string category {get;set;}
            public int dimension_x {get;set;}
            public int dimension_y {get;set;}
            public long file_size {get;set;}
            public string path {get;set;}
            public Tag[] tags {get;set;}
        }

        internal static Photo CatalogPhoto(string id)
        {
            foreach(var p in CatalogPhotos("Discover",1,1,false))
                if(p.Id==id)return p;
            throw new InvalidDataException("Unknown bundled photograph.");
        }

        static IEnumerable<Photo> CatalogPhotos(string theme,int width,int height,bool preferThumb)
        {
            foreach(string line in Catalog.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries))
            {
                string[] r=line.Split('|');
                if(!Includes(theme,r[0])) continue;
                int imageWidth=int.Parse(r[2]),imageHeight=int.Parse(r[3]);
                bool nasa=r[7]=="N", thumb=r[7]=="T";
                // Commons serves originals and official renditions separately.
                // Only use renditions explicitly listed by the imageinfo API.
                if(r[7].Length>1 && preferThumb)
                {
                    imageWidth=3840;
                    imageHeight=int.Parse(r[7].Substring(1));
                    thumb=true;
                }
                if(imageWidth<width || imageHeight<height) continue;
                string url=r[8],page="https://images.nasa.gov/details-"+r[4];
                if(!nasa)
                {
                    string name=Uri.EscapeDataString(r[8].Substring(5));
                    page="https://commons.wikimedia.org/wiki/File:"+name;
                    url=(thumb?"https://thumb.wikimedia.org/wikipedia/commons/thumb/":"https://upload.wikimedia.org/wikipedia/commons/")
                       +r[8].Substring(0,5)+name+(thumb?"/3840px-"+name:"");
                }
                yield return new Photo{Theme=theme=="Discover"?r[0]:theme,Title=r[1],Width=imageWidth,Height=imageHeight,
                        Id=(nasa?"nasa-":"wm-")+r[4],Provider=nasa?"NASA":"Wikimedia Commons",Author=r[5]+" · "+r[6],Page=page,Url=url};
            }
        }

        static readonly string[] Objects={"car","coffee","bicycle","camera","still life","motorcycle","headphones","guitar","books","sneakers"};
        int objectIndex=Environment.TickCount&0x3fffffff;
        internal string Keyword(string theme)
        {
            switch(theme)
            {
                case "Discover":return "nature";
                case "Landscapes":return "landscape";
                case "City":return "cityscape";
                case "Rain":return "rain";
                case "Ocean":return "ocean";
                case "Mountains":return "mountains";
                case "Forest":return "forest";
                case "Night":return "night";
                case Library.Moments:return Objects[(Interlocked.Increment(ref objectIndex)&int.MaxValue)%Objects.Length];
                case Library.Neon:return "cyberpunk";
                default:return null;
            }
        }

        public async Task<List<Photo>> SearchAsync(string theme,int width,int height,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            width=Math.Max(width,1);
            height=Math.Max(height,1);
            var found=new List<Photo>();
            if(theme==Library.Neon || theme=="Discover")
            {
                foreach(string row in NeonScenes)
                {
                    var r=row.Split('|');
                    int w=int.Parse(r[1]),h=int.Parse(r[2]);
                    if(w<width || h<height)continue;
                    found.Add(new Photo{Theme=Library.Neon,Id="wh-"+r[0],Provider="Wallhaven",Title=r[3],Width=w,Height=h,
                        Page="https://wallhaven.cc/w/"+r[0],Url="https://w.wallhaven.cc/full/"+r[0].Substring(0,2)+"/wallhaven-"+r[0]+".jpg"});
                }
            }
            foreach(var p in CatalogPhotos(theme,width,height,!Available("upload.wikimedia.org")))
                if(Available(new Uri(p.Url).Host))found.Add(p);
            const string host="wallhaven.cc";
            var keyword=Keyword(theme);
            if(keyword==null || offline || !Available(host) || !Available("wallhaven-search") || !Available("w.wallhaven.cc"))return found;
            bool neon=theme==Library.Neon;
            var query=neon?"+cyberpunk +scenery type:jpg -people -women -men -gore -weapon -portrait":
                "+photography +"+keyword+" type:jpg -people -women -men -anime -illustration -artwork -render -gore";
            if(theme=="Night") query+=" -sunrise -sunset -dusk -dawn -daylight -rocket -fireworks";
            int minimumWidth=Math.Max(width,height>width?1080:1920);
            int minimumHeight=Math.Max(height,height>width?1920:1080);
            var uri=new Uri("https://wallhaven.cc/api/v1/search?categories="+(neon?"110":"100")+"&purity=100&ai_art_filter=1&sorting=random&atleast="+
                minimumWidth+"x"+minimumHeight+"&q="+Uri.EscapeDataString(query));
            try
            {
                byte[] json=await Get(uri,false,cancel).ConfigureAwait(false);
                var result=new JavaScriptSerializer {MaxJsonLength=JsonLimit,RecursionLimit=10}.Deserialize<Result>(Encoding.UTF8.GetString(json));
                foreach(var e in result.data)
                {
                    int w=e.dimension_x,h=e.dimension_y;
                    if(w<width || h<height || e.purity!="sfw" || (e.category!="general" && !(neon && e.category=="anime")) || e.file_size<=0 || e.file_size>ImageLimit ||
                       Math.Min(w,h)<900 || Math.Max(w,h)<1600 || Math.Max(w,h)>12000 || (long)w*h>36000000 ||
                       !ImageUri(Https(e.path)) || !Regex.IsMatch(e.id??"","^[a-z0-9]{6}$") ||
                       !e.path.EndsWith("wallhaven-"+e.id+".jpg",StringComparison.Ordinal)) continue;
                    found.Add(new Photo{Theme=theme,Title=(theme=="Discover"?"Nature":theme)+" · "+e.id,Id="wh-"+e.id,
                        Provider="Wallhaven",Author="",Page="https://wallhaven.cc/w/"+e.id,Url=e.path,Width=w,Height=h});
                    if(found.Count>=360) break;
                }
                Pause("wallhaven-search",2);
            }
            catch(Exception)
            {
                cancel.ThrowIfCancellationRequested();
                if(Available(host)) Pause(host,600);
            }
            return found;
        }

        // Curated metadata from Wikimedia Commons and NASA's Image Library.
        // O is the original unless it exceeds our byte/edge/pixel budget. T is a 3840px Commons rendition.
        // Digits after O give the height of an optional 3840px rendition when originals are unavailable.
        // N denotes a NASA asset. The catalog contains metadata only.
        // Theme | caption | width | height | page ID | credit | license/source | rendition | path
        const string Catalog=@"
Moments|A flower grown in orbit|4928|3280|iss046e017207|Scott Kelly|NASA|N|https://images-assets.nasa.gov/image/iss046e017207/iss046e017207~orig.jpg
Moments|A floating soccer ball|4928|3280|iss050e033912|Expedition 50 crew|NASA|N|https://images-assets.nasa.gov/image/iss050e033912/iss050e033912~orig.jpg
Moments|A tomato in zero gravity|4288|2848|iss034e062045|Expedition 34 crew|NASA|N|https://images-assets.nasa.gov/image/iss034e062045/iss034e062045~orig.jpg
Moments|A drop of coffee in orbit|4928|3280|iss043e128432|Scott Kelly|NASA|N|https://images-assets.nasa.gov/image/iss043e128432/iss043e128432~orig.jpg
Moments|An apple at the window|4288|2848|iss038e029073|Expedition 38 crew|NASA|N|https://images-assets.nasa.gov/image/iss038e029073/iss038e029073~orig.jpg
Mountains|Above the Andes|5568|3712|iss058e000188|Expedition 58 crew|NASA|N|https://images-assets.nasa.gov/image/iss058e000188/iss058e000188~orig.jpg
Ocean|Indian Ocean beneath the clouds|4288|2848|iss038e036501|Expedition 38 crew|NASA|N|https://images-assets.nasa.gov/image/iss038e036501/iss038e036501~orig.jpg
Forest|Amazon rainforest from orbit|4256|2832|iss040e082349|Alexander Gerst|NASA|N|https://images-assets.nasa.gov/image/iss040e082349/iss040e082349~orig.jpg
Moments|Yellow vintage car|4752|3168|61872917|John-Mark Kuznietsov|CC0|O|d/d1/Yellow_vintage_car_(Unsplash).jpg
Moments|Vintage camera and flowers|4393|2929|61820973|Anthony DELANOIX|CC0|O|e/e1/Vintage_camera_and_flowers_(Unsplash).jpg
Moments|Coffee break|4512|3000|61798255|Javier Molina|CC0|O|8/83/Coffee_cup_(Unsplash).jpg
Moments|Coffee and vintage photos|4000|2929|61715654|Annie Spratt|CC0|O|3/30/Coffee_and_vintage_photos_(Unsplash).jpg
Moments|Breakfast and a book|5472|3648|61666177|THE 5TH|CC0|O|e/e5/Relaxing_Breakfast_(Unsplash).jpg
Moments|Black coffee|2442|1628|61805245|Isaac Benhesed|CC0|O|1/10/Minimalist_black_coffee_(Unsplash).jpg
Moments|White vintage car|4928|3264|62282814|bady qb|CC0|O|c/cf/White_vintage_car_(Unsplash).jpg
Moments|Chrome steering wheel|5006|3337|62282990|Dahan Remy|CC0|O|6/6e/Vintage_steering_wheel_(Unsplash).jpg
Moments|The old racer|5400|3600|62190130|Clem Onojeghuo|CC0|O|5/54/The_Old_racer_(Unsplash).jpg
Moments|Photographer’s essentials|3209|2407|61659319|Dmitry Ratushny|CC0|O|b/ba/Retro_items_on_white_table_(Unsplash).jpg
Moments|Bicycle with a flower box|5472|3648|61738310|ORNELLA BINNI|CC0|O|9/95/Bicycle_with_a_flower_box_(Unsplash).jpg
Moments|White bicycle|3804|2497|61734878|Natasza Remesz|CC0|O|2/28/White_bicycle_(Unsplash).jpg
Moments|Marble desk|6000|4000|62053675|Pineapple Supply Co.|CC0|O|3/3d/Marble_work_desk_(Unsplash).jpg
Moments|Houston sneakers|5760|3840|61843193|Ayo Ogunseinde|CC0|O|c/c7/Houston_sneakers_(Unsplash).jpg
Moments|Sneakers on black cubes|5184|3456|61711699|Tom Sodoge|CC0|O|e/e9/Sneakers_on_black_cubes_(Unsplash).jpg
Moments|Number three|5023|3349|61731726|Nadine Shaabana|CC0|O|1/12/White_sneakers_on_asphalt_(Unsplash).jpg
Moments|Classic cars in Oceanside|4191|2794|62090915|Vittorio Sommella|CC0|O|1/1f/Old_School_(Unsplash).jpg
City|Sunset at Nyhavn|4040|2620|73165617|Moahim|CC BY-SA 4.0|O2490|8/84/2018_-_Nyhavn_on_sunset.jpg
City|ArtScience Museum, Marina Bay Sands, Singapore|5911|3941|74555821|Basile Morin|CC BY-SA 4.0|O2560|f/f3/ArtScience_Museum,_Marina_Bay_Sands,_Singapore.jpg
City|Berlin Mitte, June 2023|4692|2933|138405644|ArildV|CC BY-SA 4.0|O2400|1/18/Berlin_Mitte_June_2023_01.jpg
City|Bern from Rosengarten|3840|1494|110900839|Daniel Kraft|CC BY-SA 3.0|T|d/d3/Bern_Panorama_von_Rosengarten_20211007.jpg
City|Frankfurt from the Kaiserdom|3840|1690|203265992|Jörg Braukmann|CC BY-SA 4.0|T|b/b7/Blick_vom_Kaiserdom_über_Frankfurt_zur_Skyline.jpg
City|London from City Hall|3840|2123|48935921|User:Colin and Kim Hansen|CC BY-SA 4.0|T|6/6d/City_of_London_skyline_from_London_City_Hall_-_Sept_2015_-_Crop_Aligned.jpg
City|Corcovado sunset silhouette|3080|2200|139893032|Jay.Jarosz|CC BY-SA 4.0|O|b/b2/Corcovado_sunset_silhouette.jpg
City|Donaucity, Vienna|3840|1990|35835775|Hubertl|CC BY-SA 4.0|T|c/c3/2014-09-29_-_Reichsbrücke-Donau_City-Sunken_City.jpg
City|Dürnstein Panorama|3840|1904|68622364|Uoaei1|CC BY-SA 4.0|T|b/b8/Dürnstein_Panorama_02.jpg
City|Frankfurt skyline, 2022|6221|4000|124294717|Jörg Braukmann|CC BY-SA 4.0|O2469|e/eb/Frankfurt_Skyline_2022_bei_Nacht.jpg
City|La Défense, Paris|2848|4288|19221034|Ros K|CC BY 2.0|O|f/f3/La_Défense,_Paris_April_2012.jpg
City|London from Waterloo Bridge|4500|2213|40314843|Diliff|CC BY-SA 3.0|O1888|7/75/London_Skyline_from_Waterloo_Bridge,_London,_UK_-_Diliff.jpg
City|Minato City, Tokyo, Japan|5995|3372|142191115|David Kernan|CC BY 4.0|O2160|3/35/Minato_City,_Tokyo,_Japan.jpg
City|Mount of Olives, Jerusalem|5000|2767|28600288|Godot13|CC BY-SA 4.0|O2125|4/4c/2013-Aerial-Mount_of_Olives.jpg
City|Nathan Phillips square - Toronto|8248|3784|18202592|Paolo Costa Baldi|CC BY-SA 3.0|O1762|9/9f/Nathan_Phillips_square_-_Toronto.jpg
City|Toulouse from Pont Saint-Pierre|5476|2085|20991344|PierreSelim|CC BY 3.0|O1462|7/7a/Panorama_from_pont_Saint-Pierre_in_Toulouse_-_2012-08-31.jpg
City|Panorama of Ajaccio, October 2026|5915|3124|202546065|Martin Falbisoner|CC BY-SA 4.0|O2028|c/c6/Panorama_of_Ajaccio,_October_2026.jpg
City|Canal Grande and Rialto Bridge, Venice|5387|2394|63018640|Martin Falbisoner|CC BY-SA 4.0|O1707|1/17/Panorama_of_Canal_Grande_and_Ponte_di_Rialto,_Venice_-_September_2017.jpg
City|Frankfurt at sunset|6000|4000|143846374|Marco Nürnberger|CC BY 2.0|O2560|a/ac/Panorama_of_Frankfurt_with_Ignatz-Bubis-Brücke_at_sunset.jpg
City|Regent Street, London|3840|1587|39487855|Benh LIEU SONG|CC BY-SA 4.0|T|1/1f/Panorama_of_the_Quadrant_on_Regent_Street.jpg
City|Potsdamer Platz, Berlin|3840|2160|44455666|Ansgar Koreng|CC BY-SA 3.0 de|T|0/02/Potsdamer_Platz,_Berlin,_151024,_ako.jpg
City|Prague skyline at dawn|4326|2618|36141174|Petar Milošević|CC BY-SA 4.0|O2324|2/2c/Prague_skyline_at_dawn.jpg
City|Prague from Petřín|8791|3303|58813723|Uoaei1|CC BY-SA 4.0|O1443|7/76/Praha_Panorama_from_Petřín_20170430.jpg
City|Place du Tertre, Paris|6000|3375|88797813|Pierre Blaché from Paris, France|CC0|O2160|0/07/Restaurants,_Place_du_Tertre,_Paris_30_September_2019.jpg
City|Riyadh skyline (2018)|4109|2311|69289480|B.alotaby|CC BY-SA 4.0|O2160|2/20/Riyadh_Skyline.jpg
City|Saint Mark's Campanile and Palazzo Ducale, Venice|4597|2366|63228874|Martin Falbisoner|CC BY-SA 4.0|O1976|d/d1/Saint_Mark's_Campanile_and_Palazzo_Ducale,_Venice,_September_2017_-2.jpg
City|Frankfurt and the European Central Bank|6803|3570|41624392|DXR|CC BY-SA 4.0|O2015|5/51/Seat_of_the_European_Central_Bank_and_Frankfurt_Skyline_at_dawn_20150422_1.jpg
City|Frankfurt am Main|3840|2698|44448489|Christian Wolf (www.c-w-design.de)|CC BY-SA 3.0 de|T|d/d7/Skyline_Frankfurt_am_Main_2015.jpg
City|Super moon over City of London from Tate Modern|4558|2564|66185487|Colin|CC BY-SA 4.0|O2160|e/e9/Super_moon_over_City_of_London_from_Tate_Modern_2018-01-31_4.jpg
City|Taipei sunrise|3840|2166|37636123|Chensiyuan, edit by DXR|CC BY-SA 4.0|T|e/e4/1_taipei_sunrise_panorama_dxr_edit_pangen_141215_1.jpg
City|Taipei 101 at sunset|5760|3840|46367789|CEphoto, Uwe Aranas|CC BY-SA 3.0|O2560|2/2d/Taipei_Taiwan_Taipei-101-Tower-01.jpg
City|Temple Mount, Jerusalem|3840|2884|30066666|Godot13|CC BY-SA 4.0|T|2/22/Jerusalem-2013(2)-Aerial-Temple_Mount-(south_exposure).jpg
City|Todi, Umbria panorama|5849|3697|34692790|Livioandronico2013|CC BY-SA 4.0|O2427|4/4c/Todi_panorama.jpg
City|Tokyo Metro and JR East at Ochanomizu, Tokyo|6511|4341|60325982|Kabelleger / David Gubler|CC BY-SA 4.0|O2560|2/22/Tokyo_Metro_and_JR_East_at_Ochanomizu,_Tokyo.jpg
City|Shibuya Crossing, Tokyo|5853|3902|74257936|Benh LIEU SONG (Flickr)|CC BY-SA 2.0|O2560|c/c5/Tokyo_Shibuya_Scramble_Crossing_2018-10-09.jpg
City|Tokyo Tower, Minato City|5991|3370|179962435|David Kernan|CC BY 4.0|O2160|6/6d/Tokyo_Tower,_Minato_City.jpg
City|Toronto August 2017|4308|3446|62533867|Arild Vågen|CC BY-SA 4.0|O3072|6/6c/Toronto_August_2017_04.jpg
City|View from Park Inn Berlin, 2013|5969|3040|29871052|Arild Vågen|CC BY-SA 3.0|O1956|6/64/View_from_Park_inn_Berlin_November_2013.jpg
City|Piran, Slovenia|5374|3386|75441114|Michal Klajban|CC BY-SA 4.0|O2419|1/19/View_to_Piran_from_St._George's_Parish_Church,_Piran,_Slovenia_11.jpg
City|Victoria Harbour from Sky100|5011|3326|29153071|Diego Delso|CC BY-SA 3.0|O2549|5/5e/Vista_del_Puerto_de_Victoria_desde_Sky100,_Hong_Kong,_2013-08-09,_DD_10.JPG
City|Vltava river in Prague|5419|3613|68504082|Dmitry A. Mottl|CC BY-SA 4.0|O2560|5/51/Vltava_river_in_Prague.jpg
City|Znojmo from the castle|3840|1458|76747060|Uoaei1|CC BY-SA 4.0|T|d/d5/Znojmo_Old_Town_Panorama_from_Castle_20190217.jpg
Forest|Beech and ferns in Gullmarsskogen|5472|3648|60336752|W.carter|CC0|O2560|b/bb/Beech_and_ferns_in_Gullmarsskogen.jpg
Forest|Bilberry bush and moss in Gullmarsskogen ravine|4363|2909|69136212|W.carter|CC0|O2560|2/2a/Bilberry_bush_and_moss_in_Gullmarsskogen_ravine.jpg
Forest|Frost along Myrstigen|5184|3456|144326195|W.carter|CC BY-SA 4.0|O2560|2/21/Hoar_frost_on_trees_along_Myrstigen_2.jpg
Forest|Beech gorge at Møns Klint|5153|3456|40209845|Slaunger|CC BY-SA 4.0|O2575|5/58/Møns_Klint_beech_trees_in_gorge_2015-04-01-4864.jpg
Forest|New snow on birch crowns in Tuntorp|4991|3327|127346228|W.carter|CC BY-SA 4.0|O2560|c/c0/New_snow_on_birch_crowns_in_Tuntorp_3.jpg
Forest|Spring forest Yyteri|4920|3155|116597692|kallerna|CC BY-SA 4.0|O2462|9/91/Spring_forest_Yyteri_3.jpg
Forest|Spruce forest at Holma|4864|3648|59873545|W.carter|CC0|O2880|3/34/Spruce_forest_at_Holma.jpg
Forest|Hald Sø, Denmark|5904|4000|47485777|Jebulon|CC0|O2602|c/ca/Trees_along_the_Hald_Sø_Viborg_Commune_Danemark.jpg
Landscapes|Schiessentümpel, Luxembourg|5045|3648|40438062|Dietmar Rabich|CC BY-SA 4.0|O2777|3/38/Waldbillig_(LU),_Schiessentümpel_--_2015_--_6033.jpg
Landscapes|Acheloos River delta|5472|3648|58791515|Dimitrios Tzortzis|CC BY-SA 4.0|O2560|0/04/A_boat_rests_unused_near_the_Acheloos_river_delta.jpg
Landscapes|Bohinj Lake|2956|1924|5671800|Smihael|CC BY-SA 3.0|O|4/46/Bohinjsko_jezero_2.jpg
Landscapes|Cappadocia from above|5184|3456|88451467|Benh LIEU SONG (Flickr)|CC BY-SA 4.0|O2560|a/a3/Cappadocia_Aerial_View_Landscape.jpg
Landscapes|Caravan in the desert|6253|4169|57358791|Sergey Pesterev|CC BY-SA 4.0|O2560|c/c6/Caravan_in_the_desert.jpg
Landscapes|Dunes of Lençóis Maranhenses, Brazil|4000|2670|49411694|Joao lara mesquita|CC BY-SA 4.0|O2563|6/6a/Os_lencois.jpg
Landscapes|Enjoying fishing at sunrise|3372|2319|133561010|Vanja Kovac|CC BY-SA 4.0|O|6/64/Enjoying_fishing_at_sunrise.jpg
Landscapes|Ethiopia - Lake Assale|6643|4429|130818987|Thomas Fuhrmann|CC BY-SA 4.0|O2560|8/8e/Ethiopia_-_Lake_Assale.jpg
Landscapes|Great Pelister Lake|3501|2334|40111709|Ptahhotep|CC BY-SA 4.0|O|f/f8/Pogled_kon_Golemo_ezero_Pelister.jpg
Landscapes|Guaratiba morning|4320|2880|40213530|Jonathan Wilkins and edited by Poco a poco|CC BY-SA 3.0|O2560|5/5c/Guaratiba_morning.jpg
Landscapes|Lake Bled and the Karawanks|7215|2673|114988475|Krzysztof Golik|CC BY-SA 4.0|O1423|b/b0/Karawanks_from_Lake_Bled_(2).jpg
Landscapes|Waterfalls on Gunung Lambak|6000|4000|148301697|Dominic Nelson|CC BY-SA 4.0|O2560|e/eb/Kluang_-_waterfalls_on_Gunung_Lambak_May_2024_01.jpg
Landscapes|Lake Gosaikunda|3840|2563|65027248|Sergey Pesterev|CC BY-SA 4.0|T|0/03/Lake_Gosaikunda.jpg
Landscapes|Lake Hvannavatn seen from Hvannhagi, Suðuroy|4200|2800|80761958|kallerna|CC BY-SA 4.0|O2560|c/c8/Hvannhagi_9.jpg
Landscapes|Lake Shkopeti|3600|2400|63365594|Pudelek|CC BY-SA 4.0|O|c/ce/Lake_Shkopeti,_Albania.jpg
Landscapes|Large cloud over Mexican landscape|6000|3406|73462291|Tomascastelazo|CC BY-SA 4.0|O2180|f/fb/Large_cloud_over_Mexican_landscape.jpg
Landscapes|Makhtesh Ramon in the Negev Desert|3840|1929|25483714|Godot13|CC BY-SA 4.0|T|a/a9/Israel-2013-Aerial_00-Negev-Makhtesh_Ramon.jpg
Landscapes|Moraca river, near Podgorica|4337|2547|35157922|Diego Delso|CC BY-SA 4.0|O2255|3/3c/Río_Moraca,_norte_de_Podgorica,_Montenegro,_2014-04-14,_DD_09.JPG
Landscapes|Morning at Tham Sakoen|3840|2560|79883640|BerryJ|CC BY-SA 4.0|T|0/0f/Morning_at_Tham_Sakoen.jpg
Landscapes|Morning in Langtang|2500|1507|59434639|Q-lieb-in|CC BY-SA 4.0|O|f/f5/Morning_in_Langtang.jpg
Landscapes|Sunrise in Langtang National Park|4000|2574|40162613|Q-lieb-in|CC BY-SA 4.0|O2471|a/a7/Paints_of_sunrise_on_Langtang_National_Park.jpg
Landscapes|Pihtsusköngäs canyon in winter|2304|3072|50693261|Tadeáš Gregor|CC BY-SA 4.0|O|d/df/Pihtsusköngäs_canyon_in_winter.jpg
Landscapes|Ribnica Lake|3072|2304|1082276|Lacen|CC BY-SA 3.0|O|9/9a/Ribnisko_jezero.jpg
Landscapes|Ugam-Chatkal rapids|6367|3593|132042982|Marat Nadjibaev|CC BY-SA 4.0|O2167|1/14/Река_Коксу_осенью_2.jpg
Landscapes|San Carlos Sonora landscape|5184|3132|46291203|Tomascastelazo|CC BY-SA 4.0|O2320|a/ae/San_Carlos_Sonora_landscape.jpg
Landscapes|Sand dunes in the Namib-Naukluft National Park|4000|1819|24507732|Yathin S Krishnappa|CC BY-SA 3.0|O1746|8/89/Namib-Naukluft_Sand_Dunes_(2011).jpg
Landscapes|Skadar Lake|5614|2785|33293266|Diego Delso|CC BY-SA 3.0|O1905|e/e8/Lago_Skadar,_Montenegro,_2014-04-14,_DD_02.JPG
Landscapes|Skradinski Buk, Krka|4896|3264|157564808|Skot|CC BY-SA 4.0|O2560|7/72/Skradinski_buk_waterfall_–_NP_Krka_–_2016.jpg
Landscapes|Soča River near Kamno|5193|4228|114579639|Krzysztof Golik|CC BY-SA 4.0|O3126|d/dd/Soca_river_near_Kamno_(8).jpg
Landscapes|Soltan Salt Lake, Iran|3840|2367|90942396|Amir Pashaei|CC BY-SA 4.0|T|f/f3/Soltan_salt_lake_iran.jpg
Landscapes|Sossusvlei Dune|2000|1333|1810774|Luca Galuzzi (Lucag)|CC BY-SA 2.5|O|4/45/Sossusvlei_Dune_Namib_Desert_Namibia_Luca_Galuzzi_2004.JPG
Landscapes|Sossusvlei Dune Ripples|4600|2746|80570743|Daniel Kraft|CC BY-SA 3.0|O2292|8/8a/Sossusvlei_Dune_Rippled_cropped.jpg
Landscapes|Sossusvlei sand dunes|2288|1712|4526023|Winfried Bruenken (Amrum)|CC BY-SA 2.5|O|c/cd/Sossusvlei_sand_dunes.jpg
Landscapes|Rays of light in Terra Ronca cave|5466|3624|40452659|Caio Ribeiro|CC BY-SA 3.0|O2546|1/1f/Caverna_Terra_Ronca,_Parque_Estadual_Terra_Ronca,_São_Domingos,_GO_2.jpg
Landscapes|Sunrise on the salt flats of Ethiopia|6423|4282|130818988|Thomas Fuhrmann|CC BY-SA 4.0|O2560|b/bd/Sunrise_at_Ethiopia´s_salt_flats.jpg
Landscapes|Sunrise from Assekrem refuge|7952|4473|199880583|IssamBarhoumi|CC BY-SA 4.0|O2160|8/80/Sunrise_from_Assekrem_refuge.jpg
Landscapes|Sunset at Port Glaud, Seychelles|5861|2469|181205761|NorbertNagel|CC BY-SA 4.0|O1618|c/c6/Sunset_-_Port_Launey_Road_-_Port_Glaud_-_Mahe_-_Seychelles_-_2.jpg
Landscapes|The Aguelmim Lake, Tikjda|5435|3623|41228618|KEBIR|CC BY-SA 3.0|O2560|9/92/The_Aguelmim_Lake,_Tikjda,_Algeria.jpg
Landscapes|The Heavenly Rara Lake|4496|3000|70651782|Prabeshsdev with additional fixes by Cart|CC BY-SA 4.0|O2562|c/c1/The_Heavenly_Rara_Lake_-_edited_2.jpg
Landscapes|Winter scene in the Pelister National Park|4928|3264|40050709|Шпиц|CC BY-SA 4.0|O2543|5/5d/Пелистер_02.jpg
Landscapes|Yarlung Tsangpo River|2000|1334|1511390|Luca Galuzzi (Lucag)|CC BY-SA 2.5|O|9/9c/Yarlong_Tsangpo.jpg
Mountains|Altay mountains|3742|2105|5855863|Dmitry A. Mottl|CC BY-SA 3.0|O|c/c8/Kazakhstan_Altay_2.jpg
Mountains|Ama Dablam base camp|3840|2560|167741441|Prasan Shrestha|CC BY-SA 4.0|T|6/6f/Ama_dablam_base_camp_glacier.jpg
Mountains|Andes mountains panoramic view|5890|2119|19522820|Paolo Costa Baldi|CC BY 3.0|O1381|6/69/Andes_mountains_panoramic_view.jpg
Mountains|Arenal volcano, Alajuela Province|7409|3105|157291331|Rhododendrites|CC BY-SA 4.0|O1609|6/69/Arenal_volcano_(70785p).jpg
Mountains|Chola Mountain Lake, Nepal|4032|2688|125190333|Vyacheslav Argenberg|CC BY 4.0|O2560|5/5f/Chola_Mountain_Lake,_Nepal.jpg
Mountains|Ciucaș Peak|3506|2329|61361338|David Marcu davidmarcu|CC0|O|0/01/Alone_in_the_unspoilt_wilderness_(Unsplash).jpg
Mountains|Durmitor mountains, Montenegro|4999|1921|83624441|Pudelek|CC BY-SA 4.0|O1476|4/4b/Durmitor_mountains,_Montenegro.jpg
Mountains|Everest, Himalayas|4032|2688|125747465|Vyacheslav Argenberg|CC BY 4.0|O2560|9/90/Everest,_Himalayas.jpg
Mountains|Everest, Nuptse and the Khumbu Glacier|3806|2688|125747460|Vyacheslav Argenberg|CC BY 4.0|O|c/c6/Everest,_Nuptse,_Khumbu_Glacier,_Nepal,_Himalayas.jpg
Mountains|Glacier valley in Khan Tengri Nature Park, Tien Shan|6000|4000|168125190|Maryliflower|CC BY-SA 4.0|O2560|3/38/Glacier_valley_in_Khan_Tengri_Nature_Park,_Tien_Shan.jpg
Mountains|Gokyo Lake, Nepal|4027|2685|124751480|Vyacheslav Argenberg|CC BY 4.0|O2560|7/7b/Gokyo_Ri_summit,_Gokyo_Lake,_Nepal,_Himalayas.jpg
Mountains|Hann Glacier, Greenland|6000|4000|52257893|Clemens Stockner|CC BY-SA 3.0|O2560|7/73/Hann_glacier.jpg
Mountains|Himalayas Langtang|3840|2563|56039656|Sergey Pesterev|CC BY-SA 4.0|T|0/0c/Himalayas_Langtang.jpg
Mountains|Himalayas, Ama Dablam, Nepal|4032|2688|125216708|Vyacheslav Argenberg|CC BY 4.0|O2560|2/29/Himalayas,_Ama_Dablam,_Nepal.jpg
Mountains|Himalayas, Cholatse, Nepal|4028|2686|125216709|Vyacheslav Argenberg|CC BY 4.0|O2561|6/68/Himalayas,_Cholatse,_Nepal.jpg
Mountains|Himalayas, Nepal|4028|2687|125216693|Vyacheslav Argenberg|CC BY 4.0|O2562|b/b9/Himalayas,_Nepal.jpg
Mountains|Hunza Valley, view from Eagle's Nest|3840|2469|64390789|Alllexxxis|CC BY-SA 4.0|T|4/47/Hunza_Valley,_view_from_Eagle's_Nest.jpg
Mountains|Julian Alps with Prisojnik and Razor|2527|1336|8484456|Michael Gäbler|CC BY 3.0|O|a/a4/Julian_Alps_with_Prisojnik_and_Razor.jpg
Mountains|Kalo Daha Lake of Ruby Valley|5464|3640|167644305|Megaurab09|CC BY-SA 4.0|O2558|a/a4/Kalo_Daha_Lake_of_Ruby_Valley.jpg
Mountains|Valleys of the Crimean Mountains|6000|4000|200159193|Vyacheslav Argenberg|CC BY 4.0|O2560|b/b4/Kokkozka_Valley,_Belbek_Valley,_Crimean_Mountains,_Crimea.jpg
Mountains|Mount Lebanon|1955|2909|8664185|Peripitus|CC BY-SA 3.0|O|f/f4/Lebanon_mountains_from_near_Maqial_el_Qalaa.jpg
Mountains|Machhapuchhre, Nepal|5325|2995|146626997|Bijay Chaurasia|CC BY-SA 4.0|O2160|2/23/Machhapuchhre_or_Fishtail_Mountain_6,993_m_(22,943_ft)-_IMG_5246.jpg
Mountains|Markakol reserve, Altay mountains|3600|2400|5858440|Dmitry A. Mottl|CC BY-SA 3.0|O|9/99/Kazakhstan_Altay_3.jpg
Mountains|Mittivakkat glacier mouth|6000|4000|50768864|Clemens Stockner|CC BY-SA 3.0|O2560|9/94/Mittivakkat_glacier_mouth.jpg
Mountains|Mount Everest|2000|1333|1810976|Luca Galuzzi (Lucag)|CC BY-SA 2.5|O|e/e7/Everest_North_Face_toward_Base_Camp_Tibet_Luca_Galuzzi_2006.jpg
Mountains|Mount Fuji at sunset, March 2025|3840|2560|164228977|Romain Guy from San Francisco, USA|CC0|T|6/66/Mount_Fuji_at_sunset,_March_2025.jpg
Mountains|Mount Herschel|2592|1944|698644|Andrew Mandemaker|CC BY-SA 2.5|O|d/db/Mt_Herschel,_Antarctica,_Jan_2006.jpg
Mountains|Chola Valley, Nepal|4032|2688|134682226|Vyacheslav Argenberg|CC BY 4.0|O2560|5/5a/Mountains_in_snow,_Mountain_lake,_Chola_Valley,_Nepal,_Himalayas.jpg
Mountains|Mountains of Wadi Shawka|5184|3888|113030211|Original: Florian Kriechbaumer Derivative work: Aristeas|CC BY-SA 4.0|O2880|5/59/Mountains_of_Wadi_Shawka_denoised.jpg
Mountains|Mustang Valley, Nepal|3840|2880|176117244|Saddam19|CC BY-SA 4.0|T|b/bc/Mustang_Valley,_Nepal.jpg
Mountains|Nežilovo Crag|4288|2657|55538403|Petrovnik|CC BY-SA 4.0|O2379|c/c9/Нежилови_Стени_доцна_наесен_(алт.).jpg
Mountains|Perito Moreno Glacier|2000|1333|1810877|Luca Galuzzi (Lucag)|CC BY-SA 2.5|O|5/5c/Perito_Moreno_Glacier_Patagonia_Argentina_Luca_Galuzzi_2005.JPG
Mountains|Pyrenees in Andorra|8185|3141|126216992|Krzysztof Golik|CC BY-SA 4.0|O1474|d/d6/Pyrenees_in_Andorra_(10).jpg
Mountains|Sagarmatha, Nepal|4032|2688|132314305|Vyacheslav Argenberg|CC BY 4.0|O2560|d/dd/Sagarmatha_Everest_Zone,_Nepal,_Himalayas.jpg
Mountains|San Juan Valley|4288|2848|24622612|Wilfredo Rodríguez (Wilfredor)|CC0|O2550|5/5a/San_Juan_Valley.jpg
Mountains|Sunset in the Himalayas|3840|2563|57551622|Sergey Pesterev|CC BY-SA 4.0|T|5/5d/Sunset_in_the_Himalayas.jpg
Mountains|Sunset view of Everest|6000|4000|134857403|Nir B. Gurung|CC BY-SA 4.0|O2560|7/72/Sunset_view_of_Everest.jpg
Mountains|Jalovec, Julian Alps|2500|1667|4569942|Christian Mehlführer|CC BY-SA 3.0|O|f/f6/Jalovec_northside_MC.jpg
Mountains|Trekking at Perito Moreno Glacier|5898|3932|156564529|Fernando|CC BY-SA 4.0|O2560|f/f3/Trekking_at_Perito_Moreno_Glacier.jpg
Mountains|Ushba with the eponymous glacier|5472|3078|146908651|Деан Лазаревски|CC BY-SA 4.0|O2160|8/84/Ushba_with_the_eponymous_glacier.jpg
Mountains|Vihren Peak, Pirin|4955|3058|29167982|Pudelek (Marcin Szala)|CC BY-SA 3.0|O2370|7/7c/Pirin_-_Vihren_peak.JPG
Mountains|View from Volcano Pacaya|4882|2746|35474290|Christopher Crouzet|CC BY-SA 4.0|O2160|a/a3/View_from_Volcano_Pacaya,_Guatemala.jpg
Mountains|Vihren and Kutelo, Bulgaria|5400|3600|158986126|kallerna|CC BY-SA 4.0|O2560|8/82/Vihren_&_Kutelo_Pirin_Mountains_Bulgaria_2025.jpg
Mountains|White Sandstone Mountains Gerakas|5100|3400|173970467|kallerna|CC BY-SA 4.0|O2560|c/cc/White_Sandstone_Mountains_Gerakas_4.jpg
Night|Inner harbour of Duisburg|2530|1630|11562102|kaʁstn Disk/Cat|CC BY-SA 3.0 de|O|6/6b/Duisburg_Innenhafen_bei_Nacht,_CN_II.jpg
Night|Salzach River at night, Salzburg|5257|2957|145335742|Max Dawncat|CC BY 2.0|O2160|f/f4/2018_-_May_-_Salzach_River_at_night_in_Salzburg.jpg
City|Albi at dusk|5169|2908|123717410|PierreSelim|CC BY 4.0|O2160|f/f9/Albi_2014-02-22_19-52-00_-_Tarn_river_at_dusk_-_7236.jpg
Landscapes|Aurora amazônica no Lago do Cuniã|5205|3031|58558810|RodrigoErse|CC BY-SA 4.0|O2236|a/a0/Aurora_amazônica_no_Lago_do_Cuniã.jpg
City|Canal of Sète at dusk|7247|4076|60363385|Christian Ferrer|CC BY 4.0|O2160|9/96/Canal_of_Sète_at_dusk_cf01.jpg
City|Château Frontenac, Québec City|5488|2600|73268054|Wilfredo Rodríguez (Wilfredor)|CC BY-SA 4.0|O1819|7/72/Château_Frontenac_city_at_night.jpg
Night|Lviv by night|6001|4000|93743864|Vian|CC BY-SA 4.0|O2560|4/48/Львівська_ратуша_вночі.jpg
City|Kødbyen by night, Copenhagen|5806|4000|156307310|Terragio67|CC BY-SA 4.0|O2646|8/80/Copenhagen,_Kødbyen_by_night,_September_2022.jpg
Night|Dotonbori at night, Osaka|3872|4738|53626288|Martin Falbisoner|CC BY-SA 4.0|O4699|4/47/Dotonbori,_Osaka,_at_night,_November_2016.jpg
City|Esplanade Riel Bridge at dusk, Winnipeg, Canada|5438|3886|195742679|Ethan Sahagun|CC BY 4.0|O2744|e/ea/Esplanade_Riel_Bridge_at_dusk,_Winnipeg,_Canada.jpg
City|Gloucester Docks at Night|4208|2243|25292951|Saffron Blaze|CC BY-SA 3.0|O2047|7/71/Gloucester_Docks_at_Night.jpeg
City|Hong Kong Harbour at night (2019)|3840|1816|82284212|Benh LIEU SONG (Flickr)|CC BY-SA 4.0|T|a/a4/Hong_Kong_Harbour_Night_2019-06-11.jpg
City|Hong Kong from Victoria Peak|4670|2000|4222127|Base64, retouched by CarolSpears|CC BY-SA 3.0|O1645|1/18/Hong_Kong_Night_Skyline.jpg
Night|La Défense de nuit, Paris, France|3937|2798|19221410|Ros K|CC BY 2.0|O2729|c/c9/La_Défense_de_nuit,_Paris,_France_2.jpg
Night|London Eye at Night|3437|3437|29869227|Martin Falbisoner|CC BY-SA 3.0|O|c/c9/London_Eye_at_Night_(long_exposure).JPG
Night|Montreal night view|3793|1380|17400669|Paolostefano1412|CC BY-SA 3.0|O|3/37/Montreal_night_view.jpg
City|London at dusk|8256|3937|30393486|Diliff|CC BY-SA 3.0|O1831|8/87/More_London_Office_Development_at_Dusk,_London,_UK_-_Diliff.jpg
Night|Night in Shinjuku|4790|3440|31796261|Martin Falbisoner|CC BY-SA 3.0|O2758|9/90/Night_in_Shinjuku_3.JPG
City|Olympic Stadium, Munich|4238|3192|27755917|Martin Falbisoner|CC BY-SA 3.0|O2892|a/ab/Olympiastadion_at_dusk.JPG
Night|Party House by night, Sofia|2436|1539|30652379|Pudelek (Marcin Szala)|CC BY-SA 3.0|O|c/c3/Party_House_by_night,_Sofia_(by_Pudelek,_cropped_by_ArionEstar).JPG
Night|Porto Alegre, Brazil|5554|3117|63970426|Felipe Valduga from Porto Alegre, Brazil|CC BY 2.0|O2155|5/52/Porto_Alegre_-_Brazil_Landscape-Night.jpg
City|Québec city at night, view from Lévis city|5882|3860|61974471|Wilfredo Rodríguez (Wilfredor)|CC BY-SA 4.0|O2520|f/f4/Québec_city_at_night,_view_from_Lévis_city.jpg
Night|Rocinha, Rio de Janeiro|3840|1722|33901547|Chensiyuan|CC BY-SA 3.0|T|2/25/1_rocinha_night_2014_panorama.jpg
Night|Rokkō Island and Higashinada-ku, Kobe|5616|3744|7525469|Laitr Keiows|CC BY-SA 3.0|O2560|5/54/Night_view_of_Rokkō_Island_and_Higashinada-ku,_Kobe,_Japan.jpg
Night|Rotterdam at night|1936|1309|2243892|Yorick Groen, edited by Arad|CC BY-SA 3.0|O|7/7f/HerdenkingVuurgrensRotterdam1940_2007_edit1.jpg
Night|San Sebastian|3897|2240|8619674|Phillip Maiwald (Nikopol)|CC BY-SA 3.0|O2207|3/3a/San_Sebastian_at_night_from_Monte_Urgull.jpg
City|Shanghai skyline at dusk|3840|1920|75995171|King of Hearts|CC BY-SA 4.0|T|d/df/Pudong_Shanghai_November_2017_panorama.jpg
Night|Shanghai skyline at night|3840|1920|75995172|King of Hearts|CC BY-SA 4.0|T|3/32/Pudong_Shanghai_November_2017_HDR_panorama.jpg
City|Siegestor Munich at Dusk|3781|1822|40766701|Martin Falbisoner|CC BY-SA 4.0|O|0/05/Siegestor_Munich_at_Dusk.JPG
City|Singapore Marina Bay Dusk|8928|3360|79286039|Benh LIEU SONG (Flickr)|CC BY-SA 4.0|O1445|b/b0/Singapore_Marina_Bay_Dusk_2018-02-27.jpg
City|Singapore skyline at dusk|5106|3404|81619823|Basile Morin|CC BY-SA 4.0|O2560|2/27/Skylines_of_the_Central_Business_District,_Singapore_at_dusk.jpg
City|Sète from Mount Saint-Clair by night, Hérault|7270|3485|40420906|Christian Ferrer|CC BY 4.0|O1841|8/89/Sète_from_Mount_Saint-Clair_by_night_01.jpg
City|Theodor Heuss Bridge at blue hour|6720|4480|77055446|Ansgar Koreng|CC BY-SA 3.0 de|O2560|2/2f/Theodor-Heuss-Brücke,_1902231957,_ako.jpg
City|Vilnius at dusk|3840|2003|37943834|Diliff|CC BY-SA 3.0|T|5/54/Vilnius_Modern_Skyline_At_Dusk,_Lithuania_-_Diliff.jpg
Night|Meteora by night|4760|3444|106230572|Argiriskaramouzas|CC BY-SA 4.0|O2778|f/f2/Μετεωρα_by_night.jpg
Ocean|Atlesh on the Black Sea|4498|2999|59330459|N 3 14 15 92 65|CC BY-SA 4.0|O2560|e/ee/Грот_на_мысе_Большой_Атлеш.jpg
Ocean|Beach of Cape Fiolent, Crimea|4912|3264|91711973|Vyacheslav Argenberg|CC BY 4.0|O2552|4/45/Beach_of_Cape_Fiolent,_Crimea.jpg
Ocean|Chaniotis beach|4780|3944|150061968|Petar Milošević|CC BY-SA 4.0|O3168|6/6e/Chaniotis_beach.jpg
Ocean|Coast of Nørre Vorupør|5124|3128|32939716|Slaunger|CC BY-SA 3.0|O2344|8/80/Nr_Vorupoer_2013-12-29_1_cropped.jpg
Ocean|Føhn Fjord, Greenland|3008|2000|24275976|Rita Willaert from 9890 Gavere, Belgium|CC BY 2.0|O|9/95/Danmark_O,_Fohn_Fjord,_Renodde.70°N_26°W_(76566707).jpg
Ocean|Dense vegetation on the shore of Brofjorden at Lahälla|3840|2560|118767613|W.carter|CC BY-SA 4.0|T|9/9b/Dense_vegetation_on_the_shore_of_Brofjorden_at_Lahälla_1.jpg
Ocean|Dunmanus Bay from Dun Lough|6000|4000|139821702|Podstawko|CC BY-SA 4.0|O2560|c/cb/Dunmanus_Bay_from_Dun_Lough.jpg
Ocean|Dwejra coast and tower|8205|4010|196584619|The Cosmonaut|CC BY-SA 2.5 ca|O1877|f/f6/Dwejra_coast_and_tower_3.jpg
Ocean|El Guamache Bay, Margarita island|4169|2769|23598421|Wilfredo Rodríguez (Wilfredor)|CC0|O2550|d/d8/El_Guamache_Bay,_Margarita_island.jpg
Ocean|Gjipe beach|2304|1536|36499385|Pudelek|CC BY-SA 3.0|O|1/11/Gjipe_beach,_Albania.JPG
Ocean|Kasumi Coast, Japan|4440|2960|11007588|663highland|CC BY 2.5|O2560|e/e2/Imagoura_Kasumi_Coast04bs4440.jpg
Ocean|Island of Prvić (Krk)|4575|2068|30994791|Ruta Badina|CC BY-SA 3.0|O1736|8/87/Island_of_Prvić_(Krk).jpg
Ocean|Kardamos beach - Imbros/Gökçeada|4212|2803|11837489|User:Ggia|CC BY-SA 3.0|O2555|8/8d/20100524_Kardamos_beach_Imbros_Gökçeada_Turkey.jpg
Ocean|Korsö, Kroksö and Sandön (Sandhamn) islands|6016|4016|25130061|Arild Vågen|CC BY-SA 3.0|O2563|c/ca/Korsö_Kroksö_Sandön_February_2013.jpg
Ocean|Coastal cottage, Faroe Islands|3840|2560|113463249|Sanshiro KUBOTA from London, UK|CC BY 2.0|T|2/29/Lonely_house_on_the_coast_near_Eiði_-_Faroe_Islands_(50413406426).jpg
Ocean|North Sea coastline at Nørre Vorupør|4910|2156|22781468|Slaunger|CC BY-SA 3.0|O1686|b/b0/Nørre_Vorupør_Coast_one_third_sky_2012-11-18.jpg
Ocean|Nunâ Island, Greenland|5249|2914|2587669|Kim Hansen|CC BY-SA 3.0|O2132|8/8b/Nunâ_island_Upernavik_district_2007-08-09_3.jpg
Ocean|Nørre Vorupør beach|3840|1920|59629224|Colin|CC BY-SA 4.0|T|d/d7/Nørre_Vorupør_beach,_2017-04-14_4.jpg
Landscapes|Onelli bay, Los Glaciares national park|2000|1333|1814378|Luca Galuzzi (Lucag)|CC BY-SA 2.5|O|2/23/Bahía_Onelli_Parque_Nacional_Los_Glaciares_Patagonia_Argentina_Luca_Galuzzi_2005.JPG
Ocean|Padar Island, Indonesia|5800|3872|175969753|Jakub Hałun|CC BY 4.0|O2564|7/7b/Padar_Island,_Komodo_National_Park,_Indonesia,_20250822_0929_2659.jpg
Ocean|Playa Noordhoek, Sudáfrica|3840|1922|72561755|Diego Delso|CC BY-SA 4.0|T|9/90/Playa_Noordhoek,_Sudáfrica,_2018-07-23,_DD_126.jpg
Ocean|Preveli Palm Beach panorama|6000|3000|34841661|Uoaei1|CC BY-SA 4.0|O1920|0/0c/Preveli_Palm_Beach_Panorama_02.JPG
Ocean|Sea caves Cape Greco|5000|3260|94837150|kallerna|CC BY-SA 4.0|O2504|c/c1/Sea_caves_Cape_Greco_2.jpg
Ocean|Shark Observatory Bay|5700|3333|194405648|The Cosmonaut|CC BY-SA 2.5 ca|O2245|e/e3/Shark_Observatory_Bay_2024-08-31.jpg
Ocean|Sunset at Noronhas' beach|3216|2136|40092680|NicolasAlbuquerqueWolf|CC BY-SA 3.0|O|1/1f/Sunset_at_Noronhas'_beach.jpg
Ocean|Sunset over the ice of Brofjorden|4884|3239|116006997|W.carter|CC BY-SA 4.0|O2547|8/8e/Sunset_over_the_ice_of_Brofjorden_1.jpg
Ocean|The archaeological site, and the bay of Komos|4592|2942|39148138|Jebulon|CC0|O2460|3/3f/Komos_site_baie_Crète.jpg
Ocean|Black Sea from Ai-Petri|3000|1345|6033033|Dmitry A. Mottl|CC BY-SA 3.0|O|c/c9/Gaspra-AiPetri.jpg
Ocean|Ussangoda N.P. beach|3840|2400|89640439|A.Savin|FAL|T|9/9d/SL_Ussangoda_NP_asv2020-01_img06.jpg
Ocean|Vassholmen island outside Väjern harbor, Kungshamn|5325|3401|100101635|W.carter|CC BY-SA 4.0|O2453|3/33/Vassholmen_island_outside_Väjern_harbor,_Kungshamn_4.jpg
Rain|Rain over Beinn Eich, Luss Hills, Scotland|5471|3029|76176308|Michal Klajban|CC BY-SA 4.0|O2126|d/da/Rain_over_Beinn_Eich,_Luss_Hills,_Scotland.jpg
Rain|Rain over Holma marina|4925|2770|80051015|W.carter|CC0|O2160|c/c1/Rain_over_Holma_marina.jpg
Rain|Nathan Road in heavy rain|6048|4024|177305510|Benlisquare|CC BY-SA 4.0|O2555|5/52/Cars_crossing_intersection_on_Nathan_Road_during_heavy_rain.jpg
Rain|Raindrops on a spider web|6016|4012|128683937|Iurie Nistor|CC0|O2561|2/21/Spider_web_with_rain_drops.jpg
Rain|Rain rings in a puddle, Tuntorp|4925|2770|129919118|W.carter|CC BY-SA 4.0|O2160|3/35/Rain_on_a_puddle_in_Tuntorp_2.jpg
Rain|Spring grass in the rain|6016|4012|130742930|Iurie Nistor|CC0|O2561|b/be/Spring_grass_with_rain_drops_on_it.jpg
Rain|Drops on a leaf|3887|2432|130856319|ponafotkas from Kiev, Ukraine|CC BY-SA 2.0|O2403|0/0b/Rain_drops_(37178008732).jpg
Rain|Rain shower over Southland Field|5184|3456|152330761|Ebenap|CC0|O2560|6/68/Southland_Field_with_a_Rain_Shower.jpg
Rain|Raindrops on a blue umbrella|4000|1848|156242846|CorraleH|CC0|O1774|d/d2/Rain_on_a_blue_umbrella.jpg
Rain|Rain on glass from below|5184|3456|42040094|Tomascastelazo|CC BY-SA 4.0|O2560|d/d3/Rain_on_glass_from_below.jpg
Rain|Rain on a window|3728|3000|54461978|W.carter|CC BY-SA 4.0|O|4/42/Rain_on_a_window.jpg
Rain|Purple rain on a roof|4737|3078|69918182|W.carter|CC0|O2495|7/79/Purple_rain_on_roof.jpg
Rain|Raindrops on a blade of grass|5184|2920|75566102|VillageHero from Ulm, Germany|CC BY-SA 2.0|O2163|c/c2/Rain_Drops_Macro_1_(30713308324).jpg
Night|Milky Way above Glacier National Park|1920|1280|124590738|Brad Caldwell|CC0|O|a/a0/MilkyWayGlacierNational.jpg
Night|Milky Way above Moke Lake|5479|2160|181431302|Paul Stewart|CC0|O1514|b/be/Moke_Lake_-_Milky_Way.jpg
Night|Aurora Borealis|4928|3280|iss043e059141|Samantha Cristoforetti|NASA|N|https://images-assets.nasa.gov/image/iss043e059141/iss043e059141~orig.jpg
Night|The aurora borealis blankets the Earth|1920|1280|iss072e159172|ISS crew|NASA|N|https://images-assets.nasa.gov/image/iss072e159172/iss072e159172~large.jpg
Night|Aurora over Earth|5568|3712|iss059e001224|David Saint-Jacques|NASA|N|https://images-assets.nasa.gov/image/iss059e001224/iss059e001224~orig.jpg
Night|An aurora folds through Earth's atmosphere|1920|1280|iss072e023504|ISS crew|NASA|N|https://images-assets.nasa.gov/image/iss072e023504/iss072e023504~large.jpg
Night|Stars glitter above aurora in Earth's atmosphere|1920|1280|iss071e564695|ISS crew|NASA|N|https://images-assets.nasa.gov/image/iss071e564695/iss071e564695~large.jpg";
    }
}
