using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Negar
{
    internal static class Desktop
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Negar";
        const int PositionFit = 3;

        static string StartupCommand { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }

        public static bool Startup
        {
            get
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                        return key != null && string.Equals(key.GetValue(RunName) as string,
                            StartupCommand, StringComparison.OrdinalIgnoreCase);
                }
                catch (UnauthorizedAccessException) { return false; }
                catch (System.Security.SecurityException) { return false; }
                catch (IOException) { return false; }
            }
            set
            {
                if (value)
                {
                    if (StartupCommand.Length > 260)
                        throw new IOException("Move Negar to a shorter path to use startup.");
                    using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                        key.SetValue(RunName, StartupCommand, RegistryValueKind.String);
                }
                else if (Startup)
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                        if (key != null) key.DeleteValue(RunName, false);
                }
            }
        }

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        // A worker may inherit a different DPI policy from the Forms UI.
        static IntPtr UseMonitorPixels()
        {
            try { return SetThreadDpiAwarenessContext(new IntPtr(-3)); } // per-monitor aware
            catch (EntryPointNotFoundException) { return IntPtr.Zero; } // Windows 10 before 1607
        }

        public static Size TargetSize()
        {
            var old = UseMonitorPixels();
            try
            {
                var size = new Size(GetSystemMetrics(0), GetSystemMetrics(1)); // primary display
                return size.Width > 0 && size.Height > 0 ? size : new Size(1920, 1080);
            }
            finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        }

        public static Size[] DisplaySizes()
        {
            var sizes=new List<Size>{TargetSize()};
            try
            {
                var shell = (IDesktopWallpaper)new DesktopWallpaper();
                try
                {
                    foreach (var size in Attached(shell).Values)
                        if(!sizes.Contains(size)) sizes.Add(size);
                }
                finally { Marshal.ReleaseComObject(shell); }
            }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidCastException) { }
            return sizes.ToArray();
        }

        public static Size RequiredSize()
        {
            var required=Size.Empty;
            foreach(var size in DisplaySizes())
                required = new Size(Math.Max(required.Width, size.Width), Math.Max(required.Height, size.Height));
            return required;
        }

        public static bool Qualifies(Size photo, Size required)
        {
            return required.Width > 0 && required.Height > 0 &&
                photo.Width >= required.Width && photo.Height >= required.Height;
        }

        static void Draw(Graphics g, Image image, Rectangle destination, Adjustments adjustments=default(Adjustments))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var edge = new ImageAttributes())
            {
                edge.SetWrapMode(WrapMode.TileFlipXY);
                adjustments.Configure(edge);
                g.DrawImage(image, destination, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edge);
            }
        }

        // Compute in source pixels so the crop is identical at preview and desktop sizes.
        internal static RectangleF CenterCrop(Size source, Size screen)
        {
            double factor=Math.Min((double)source.Width/screen.Width,(double)source.Height/screen.Height);
            float w=(float)(screen.Width*factor),h=(float)(screen.Height*factor);
            return new RectangleF((source.Width-w)/2f,(source.Height-h)/2f,w,h);
        }

        public static Bitmap Preview(Image image, Size screen, Framing mode, Adjustments adjustments=default(Adjustments), int limit=2048)
        {
            double scale=Math.Min(1,Math.Min((double)limit/Math.Max(screen.Width,screen.Height),
                Math.Min((double)image.Width/screen.Width,(double)image.Height/screen.Height)));
            return Render(image,Math.Max(1,(int)Math.Round(screen.Width*scale)),
                Math.Max(1,(int)Math.Round(screen.Height*scale)),screen,mode,adjustments);
        }

        public static Bitmap Compose(Image image, int width, int height, Framing mode=Framing.Fill, Adjustments adjustments=default(Adjustments))
        {
            if (image == null) throw new ArgumentNullException("image");
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height > 34000000)
                throw new ArgumentOutOfRangeException("width", "Unsupported canvas size.");
            if (!Qualifies(image.Size, new Size(width, height)))
                throw new InvalidDataException("This photo is smaller than the display.");
            return Render(image,width,height,new Size(width,height),mode,adjustments);
        }

        static Bitmap Render(Image image,int width,int height,Size screen,Framing mode,Adjustments adjustments)
        {
            double scale = Math.Min((double)width / image.Width, (double)height / image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            var canvas = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(canvas))
                {
                    if(mode==Framing.Fill)
                    {
                        RectangleF crop=CenterCrop(image.Size,screen);
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        using(var edges=new ImageAttributes())
                        {
                            edges.SetWrapMode(WrapMode.TileFlipXY);
                            adjustments.Configure(edges);
                            g.DrawImage(image,new Rectangle(0,0,width,height),crop.X,crop.Y,
                                crop.Width,crop.Height,GraphicsUnit.Pixel,edges);
                        }
                        return canvas;
                    }
                    g.Clear(Color.FromArgb(21, 25, 34));
                    if (w != width || h != height)
                    {
                        // A tiny low-pass sample of the photo yields soft, related colors in
                        // the margins without a full-resolution blur or another large buffer.
                        using (var tint = new Bitmap(16, 16, PixelFormat.Format24bppRgb))
                        {
                            using (var sampler = Graphics.FromImage(tint))
                                Draw(sampler, image, new Rectangle(0, 0, tint.Width, tint.Height), adjustments);
                            Draw(g, tint, new Rectangle(0, 0, width, height));
                        }
                        using (var veil = new SolidBrush(Color.FromArgb(119, 8, 12, 21)))
                            g.FillRectangle(veil, 0, 0, width, height);
                    }
                    Draw(g, image, new Rectangle((width - w) / 2, (height - h) / 2, w, h), adjustments);
                }
                return canvas;
            }
            catch { canvas.Dispose(); throw; }
        }

        // Vtable order follows ShObjIdl_core.h. Preserve GetMonitorRECT's S_FALSE
        // because Windows remembers disconnected monitors as well as attached ones.
        [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")]
        class DesktopWallpaper { }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int Left, Top, Right, Bottom; }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string path);
            void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
            void GetMonitorDevicePathCount(out uint count);
            [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out Rect result);
            void SetBackgroundColor(uint color);
            void GetBackgroundColor(out uint color);
            void SetPosition(int position);
            void GetPosition(out int position);
        }

        static Dictionary<string, Size> Attached(IDesktopWallpaper shell)
        {
            var result = new Dictionary<string, Size>();
            var old = UseMonitorPixels();
            try
            {
                uint count;
                shell.GetMonitorDevicePathCount(out count);
                for (uint i = 0; i < count; ++i)
                {
                    string monitor;
                    Rect rect;
                    shell.GetMonitorDevicePathAt(i, out monitor);
                    int hr = shell.GetMonitorRECT(monitor, out rect);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                    if (hr == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top)
                        result[monitor] = new Size(rect.Right - rect.Left, rect.Bottom - rect.Top);
                }
                return result;
            }
            finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        }

        internal static void Save(Image image, Size size, string path, Framing mode, Adjustments adjustments=default(Adjustments))
        {
            // Uncompressed 24-bit BMP keeps the final pixels intact without encoder overhead.
            using (var canvas = Compose(image, size.Width, size.Height,mode,adjustments))
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                canvas.Save(file, ImageFormat.Bmp);
        }

        static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void RemoveOldRenders(string folder, ICollection<string> keep)
        {
            try
            {
                foreach (string path in Directory.EnumerateFiles(folder, "Negar-*.bmp"))
                {
                    Guid id;
                    var name = Path.GetFileNameWithoutExtension(path);
                    if (name.StartsWith("Negar-", StringComparison.Ordinal) &&
                        Guid.TryParseExact(name.Substring(6), "N", out id) && !keep.Contains(path))
                        TryDelete(path);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Call only for a deliberate application or an enabled rotation. The source
        // path is a validated, orientation-normalized image from the local library.
        public static void Apply(string imagePath, string outputFolder, Framing mode, Adjustments adjustments)
        {
            string folder = Path.GetFullPath(outputFolder);
            var shell = (IDesktopWallpaper)new DesktopWallpaper();
            var pending = new HashSet<string>();
            try
            {
                var monitors = Attached(shell);
                if (monitors.Count == 0) throw new InvalidOperationException("No active display was found.");
                var paths = new Dictionary<Size, string>();
                // Finish encoding every distinct size before changing any setting.
                using (var image = Image.FromFile(imagePath))
                {
                    foreach (var size in monitors.Values)
                        if (!Qualifies(image.Size, size))
                            throw new InvalidDataException("This photo is smaller than a connected display.");
                    Directory.CreateDirectory(folder);
                    foreach (var size in monitors.Values)
                    {
                        if (paths.ContainsKey(size)) continue;
                        var path = Path.Combine(folder, "Negar-" + Guid.NewGuid().ToString("N") + ".bmp");
                        pending.Add(path);
                        Save(image, size, path, mode, adjustments);
                        paths.Add(size, path);
                    }
                    // A laptop can be docked or rotated while the renders are being prepared.
                    monitors = Attached(shell);
                    if (monitors.Count == 0) throw new InvalidOperationException("No active display was found.");
                    foreach (var size in monitors.Values)
                    {
                        if (!Qualifies(image.Size, size))
                            throw new InvalidDataException("This photo is smaller than a connected display.");
                        if (!paths.ContainsKey(size))
                            throw new InvalidOperationException("Your display configuration changed. Try again.");
                    }
                }
                int previous;
                shell.GetPosition(out previous);
                if (previous != PositionFit) shell.SetPosition(PositionFit);
                bool changed = false;
                try
                {
                    foreach (var monitor in monitors)
                    {
                        shell.SetWallpaper(monitor.Key, paths[monitor.Value]);
                        pending.Remove(paths[monitor.Value]);
                        changed = true;
                    }
                }
                catch
                {
                    if (!changed && previous != PositionFit)
                    {
                        try { shell.SetPosition(previous); }
                        catch (COMException) { }
                    }
                    throw;
                }
                RemoveOldRenders(folder, paths.Values);
            }
            finally
            {
                Marshal.ReleaseComObject(shell);
                foreach (string path in pending) TryDelete(path);
            }
        }
    }
}
