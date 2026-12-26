using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Negar
{
    // One speculative download per selection. No library mutation or desktop writes here.
    internal sealed class PhotoFeed : IDisposable
    {
        internal sealed class Download
        {
            internal Photo Photo;
            internal byte[] Bytes;
        }

        readonly Sources sources;
        readonly Random random=new Random();
        CancellationTokenSource request;
        Task<Download> pending;
        string selection;
        Size required;
        internal string Theme {get;private set;}
        internal bool HasRequest(string choice,Size size)
        {
            return pending!=null && selection==choice && required==size;
        }

        internal PhotoFeed(Sources service){sources=service;}
        internal void Start(string choice,string theme,Size size,IEnumerable<string> excluded)
        {
            if(HasRequest(choice,size) && Theme==theme)return;
            Clear();
            selection=choice;
            required=size;
            Theme=theme;
            var skip=new HashSet<string>(excluded);
            request=new CancellationTokenSource(TimeSpan.FromSeconds(18));
            var token=request.Token;
            var seed=random.Next();
            pending=Task.Run(()=>Fetch(theme,size,skip,seed,token));
        }
        internal async Task<Download> Take(bool wait,CancellationToken cancel)
        {
            var current=pending;
            if(current==null || (!wait && !current.IsCompleted))return null;
            var interrupted=new TaskCompletionSource<bool>();
            using(cancel.Register(()=>interrupted.TrySetResult(true)))
            {
                if(await Task.WhenAny(current,interrupted.Task)!=current)
                {
                    if(current==pending)Clear();
                    cancel.ThrowIfCancellationRequested();
                    return null;
                }
                var value=await current;
                cancel.ThrowIfCancellationRequested();
                if(current!=pending)return null;
                Clear();
                return value;
            }
        }
        async Task<Download> Fetch(string theme,Size size,HashSet<string> skip,int seed,CancellationToken cancel)
        {
            try
            {
                var rng=new Random(seed);
                var all=await sources.SearchAsync(theme,size.Width,size.Height,cancel).ConfigureAwait(false);
                var groups=all.Where(p=>!skip.Contains(p.Id))
                    .OrderByDescending(p=>Controller.Score(p,size)+rng.NextDouble()*0.55)
                    .GroupBy(p=>new Uri(p.Url).Host).Select(g=>g.Take(3).ToArray()).ToArray();
                // Try one related original per provider before trying its next hit.
                // A slow host has a separate time budget. No single site consumes the entire attempt.
                for(int round=0;round<3;round++)
                foreach(var group in groups)
                {
                    if(round>=group.Length)continue;
                    cancel.ThrowIfCancellationRequested();
                    var candidate=group[round];
                    using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel))
                    {
                        limit.CancelAfter(TimeSpan.FromSeconds(groups.Length>1?5:12));
                        try
                        {
                            var bytes=await sources.DownloadAsync(candidate,limit.Token).ConfigureAwait(false);
                            var pixels=Photos.Inspect(bytes);
                            if(!Desktop.Qualifies(pixels,size) && !Desktop.Qualifies(new Size(pixels.Height,pixels.Width),size))continue;
                            return new Download{Photo=candidate,Bytes=bytes};
                        }
                        catch(Exception ex)
                        {
                            cancel.ThrowIfCancellationRequested();
                            Debug.WriteLine("Skipped provider candidate: "+ex.Message);
                        }
                    }
                }
            }
            catch(OperationCanceledException){}
            catch(Exception ex){Debug.WriteLine("Online search unavailable: "+ex.Message);}
            return null;
        }
        internal void Clear()
        {
            if(request!=null){request.Cancel();request.Dispose();request=null;}
            pending=null;
            selection=Theme=null;
        }
        public void Dispose(){Clear();}
    }
}
