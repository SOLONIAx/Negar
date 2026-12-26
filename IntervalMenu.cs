using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Negar
{
    internal sealed partial class MainForm
    {
        static readonly int[] intervalPresets = { 5, 15, 30, 50, 60, 120, 240, 360, 720, 1440 };
        internal ContextMenuStrip intervalMenu;

        void ShowIntervals()
        {
            if (c.Busy) return;
            if (intervalMenu == null)
            {
                intervalMenu = new ContextMenuStrip {
                    AccessibleName = "Change wallpaper every",
                    ShowImageMargin = false, ShowCheckMargin = true, Font = regular
                };
                if (!SystemInformation.HighContrast)
                {
                    intervalMenu.Renderer = new IntervalRenderer();
                    intervalMenu.BackColor = Rail;
                    intervalMenu.ForeColor = White;
                }
                period.Disposed += delegate { intervalMenu.Dispose(); };
                foreach (int minutes in intervalPresets)
                {
                    string label = minutes == 60 ? "1 hour" : minutes == 1440 ? "1 day" : Interval(minutes);
                    AddInterval(minutes, label);
                }
                intervalMenu.Items.Add(new ToolStripSeparator());
                AddInterval(0, "Custom…");
            }

            // Settings and the picker always read the same persisted interval.
            bool custom = !intervalPresets.Contains(c.Minutes);
            foreach (var item in intervalMenu.Items.OfType<ToolStripMenuItem>())
            {
                int value = (int)item.Tag;
                item.Checked = value == 0 ? custom : value == c.Minutes;
                if (value == 0) item.Text = custom ? "Custom (" + Interval(c.Minutes) + ")…" : "Custom…";
                if (!SystemInformation.HighContrast) item.ForeColor = item.Checked ? Accent : White;
            }
            intervalMenu.MinimumSize = new Size(period.Width, 0);
            intervalMenu.Show(period, new Point(0, -Px(5)), ToolStripDropDownDirection.AboveRight);
        }

        void AddInterval(int minutes, string label)
        {
            var item = new ToolStripMenuItem(label) {
                Name = minutes == 0 ? "IntervalCustom" : "Interval" + minutes,
                Tag = minutes, Padding = new Padding(Px(4), Px(4), Px(6), Px(4))
            };
            item.Click += delegate {
                intervalMenu.Close();
                if (minutes == 0) c.CustomInterval();
                else if (minutes != c.Minutes) c.Minutes = minutes;
            };
            intervalMenu.Items.Add(item);
        }

        // Keep native keyboard navigation and checked accessibility state.
        sealed class IntervalRenderer : ToolStripProfessionalRenderer
        {
            internal IntervalRenderer() : base(new TrayColors()) { RoundedEdges = false; }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
            {
                using (var fill = new SolidBrush(Rail)) e.Graphics.FillRectangle(fill, e.AffectedBounds);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                float unit = Math.Max(1f, r.Width / 16f);
                var state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Accent, unit * 2) { LineJoin = LineJoin.Round })
                    e.Graphics.DrawLines(pen, new[] {
                        new PointF(r.Left + 2 * unit, r.Top + 8 * unit),
                        new PointF(r.Left + 6 * unit, r.Top + 12 * unit),
                        new PointF(r.Left + 14 * unit, r.Top + 4 * unit)
                    });
                e.Graphics.Restore(state);
            }
        }
    }
}
