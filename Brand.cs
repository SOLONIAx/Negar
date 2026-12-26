using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Negar
{
    internal static class Brand
    {
        public const string Name = "Negar";

        // The narrow arch tip and the g descender make geometric centering
        // look high. Lower the lettering in proportion to the rendered arch.
        public static Bitmap Header(int width, int height)
        {
            var result = new Bitmap(width, height);
            using (var stream = typeof(Brand).Assembly.GetManifestResourceStream("Negar.png"))
            using (var arch = Image.FromStream(stream))
            using (var g = Graphics.FromImage(result))
            using (var face = new Font("Segoe UI Semibold", 32, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var path = new GraphicsPath())
            {
                path.AddString(Name, face.FontFamily, (int)face.Style, 32, PointF.Empty, StringFormat.GenericTypographic);
                var ink = path.GetBounds();
                float side = Math.Min(width * .312f, height * .73f);
                float gap = width * .052f;
                float scale = Math.Min(width * .445f / ink.Width, height * .44f / ink.Height);
                float left = (width - side - gap - ink.Width * scale) / 2;
                float start = left + side + gap;
                using (var transform = new Matrix(scale, 0, 0, scale, start - ink.Left * scale,
                    (height - ink.Height * scale) / 2 + side * .085f - ink.Top * scale))
                    path.Transform(transform);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(arch, new RectangleF(left, (height - side) / 2, side, side));
                using (var gradient = new LinearGradientBrush(path.GetBounds(), MainForm.White,
                    Color.FromArgb(188, 203, 255), LinearGradientMode.Horizontal))
                    g.FillPath(gradient, path);
            }
            return result;
        }
    }

    internal sealed class TrayColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return MainForm.Rail; } }
        public override Color MenuBorder { get { return MainForm.Line; } }
        public override Color MenuItemSelected { get { return MainForm.Selected; } }
        public override Color MenuItemBorder { get { return MainForm.Accent; } }
        public override Color SeparatorDark { get { return MainForm.Line; } }
        public override Color SeparatorLight { get { return MainForm.Rail; } }
    }
}
