using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;

namespace Negar
{
    // Bounded, process-local UI cache. The desktop compositor always opens the original.
    internal static class PreviewCache
    {
        const long Budget=96L*1024*1024;
        sealed class Entry
        {
            internal string Key;
            internal Bitmap Picture;
            internal long Bytes;
        }
        static readonly LinkedList<Entry> entries=new LinkedList<Entry>();
        static long used;
        internal static long Bytes {get{lock(entries)return used;}}
        static Bitmap Copy(string key)
        {
            lock(entries)
            {
                for(var n=entries.First;n!=null;n=n.Next)
                {
                    if(n.Value.Key!=key)continue;
                    entries.Remove(n);
                    entries.AddFirst(n);
                    return (Bitmap)n.Value.Picture.Clone();
                }
            }
            return null;
        }
        static void Remember(string key,Bitmap image)
        {
            lock(entries)
            {
                foreach(var e in entries)if(e.Key==key)return;
                long bytes=(long)image.Width*image.Height*4;
                while(used+bytes>Budget && entries.Count>0)
                {
                    var item=entries.Last.Value;
                    entries.RemoveLast();
                    item.Picture.Dispose();
                    used-=item.Bytes;
                }
                entries.AddFirst(new Entry{Key=key,Picture=(Bitmap)image.Clone(),Bytes=bytes});
                used+=bytes;
            }
        }
        internal static void Clear()
        {
            lock(entries)
            {
                foreach(var item in entries)item.Picture.Dispose();
                entries.Clear();used=0;
            }
        }

        static string Stamp(string path)
        {
            var file=new FileInfo(path);
            return path+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks;
        }
        internal static Bitmap Frame(string path, Size display,Framing mode,Adjustments colors)
        {
            string key=Stamp(path)+"|"+display+"|"+mode+"|"+colors.Brightness+"|"+colors.Contrast+"|"+colors.Saturation+"|"+colors.Warmth;
            var hit=Copy(key);
            if(hit!=null)return hit;
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var source=Image.FromStream(file,false,false))
            {
                var image=Desktop.Preview(source,display,mode,colors);
                Remember(key,image);
                return image;
            }
        }

        // Decode JPEGs at thumbnail scale through Windows Imaging Component.
        internal static Bitmap Thumbnail(string path)
        {
            string key=Stamp(path);
            var hit=Copy(key);
            if(hit!=null)return hit;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            {
                int w,h;
                using(var header=Image.FromStream(stream,false,false))
                {
                    w=header.Width;h=header.Height;
                    if(w>12000 || h>12000 || (long)w*h>36000000)
                        throw new InvalidDataException("Photo exceeds supported dimensions.");
                }
                stream.Position=0;
                try
                {
                    var decoder=new BitmapImage();
                    decoder.BeginInit();
                    decoder.CacheOption=BitmapCacheOption.OnLoad;
                    decoder.StreamSource=stream;
                    if(w>=h)decoder.DecodePixelWidth=Math.Min(w,600);
                    else decoder.DecodePixelHeight=Math.Min(h,600);
                    decoder.EndInit();
                    var pixels=new FormatConvertedBitmap(decoder,System.Windows.Media.PixelFormats.Bgr24,null,0);
                    if(pixels.PixelWidth>600 || pixels.PixelHeight>600)throw new InvalidDataException();
                    var image=new Bitmap(pixels.PixelWidth,pixels.PixelHeight,PixelFormat.Format24bppRgb);
                    try
                    {
                        var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.WriteOnly,image.PixelFormat);
                        try{pixels.CopyPixels(System.Windows.Int32Rect.Empty,data.Scan0,data.Stride*data.Height,data.Stride);}
                        finally{image.UnlockBits(data);}
                        Remember(key,image);
                        return image;
                    }
                    catch{image.Dispose();throw;}
                }
                catch(Exception error)
                {
                    if(error is NotSupportedException || error is FormatException || error is InvalidOperationException)
                        throw new InvalidDataException("Invalid thumbnail.",error);
                    throw;
                }
            }
        }
    }
}
