using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Negar
{
    internal static partial class Tests
    {
        static ContextMenuStrip OpenIntervals(MainForm main)
        {
            var button = main.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Every "));
            Check(button.Visible && main.ClientRectangle.Contains(button.Bounds),
                "Home interval button visible and in bounds");
            button.PerformClick();
            var menu = main.intervalMenu;
            Check(menu != null && menu.Visible && menu.SourceControl == button &&
                menu.Items.OfType<ToolStripMenuItem>().Count(item => item.Checked) == 1,
                "Home interval button opens the menu directly and marks one value");
            return menu;
        }

        static void IntervalChecks(string root)
        {
            var lib = Library.Open(Path.Combine(root, "IntervalChecks"));
            lib.Remember(Sample(lib, 1));
            int writes = 0;
            using (var c = new Controller(lib, (path, folder, mode, colors) => writes++, true, () => new Size(320, 180)))
            using (var main = new MainForm(c) { Opacity = 0, ShowInTaskbar = false })
            {
                c.Initialize();
                Wait(() => !c.Busy);
                main.Show();
                var menu = OpenIntervals(main);
                Check(new[] { 30, 50, 60, 120 }.All(n => menu.Items.ContainsKey("Interval" + n)) &&
                    ((ToolStripMenuItem)menu.Items["Interval120"]).Checked, "Interval presets and current two-hour choice");
                menu.Items["Interval50"].PerformClick();
                Check(!menu.Visible && c.Minutes == 50 && !c.Running && writes == 0 &&
                    Library.Open(lib.Root).Minutes == 50, "50 minutes persists immediately without starting rotation");

                main.Size = main.MinimumSize;
                menu = OpenIntervals(main);
                Check(((ToolStripMenuItem)menu.Items["Interval50"]).Checked, "Compact picker reflects saved choice");
                DialogCheck(main, "custom interval", typeof(SettingsForm), dialog => {
                    var input = (NumericUpDown)dialog.Controls.Find("SettingsMinutes", true).Single();
                    Check(input.Visible && input.Value == 50, "Custom opens the current interval in Settings");
                    input.Value = 37;
                    ((Button)dialog.Controls.Find("SettingsSave", true).Single()).PerformClick();
                }, () => menu.Items["IntervalCustom"].PerformClick());
                menu = OpenIntervals(main);
                var custom = (ToolStripMenuItem)menu.Items["IntervalCustom"];
                Check(custom.Checked && custom.Text.Contains("37") && Library.Open(lib.Root).Minutes == 37,
                    "Saved custom minutes appear in the compact menu");
                DialogCheck(main, "custom interval cancel", typeof(SettingsForm), dialog => {
                    ((NumericUpDown)dialog.Controls.Find("SettingsMinutes", true).Single()).Value = 15;
                    ((Button)dialog.Controls.Find("SettingsCancel", true).Single()).PerformClick();
                }, custom.PerformClick);
                Check(c.Minutes == 37 && !c.Running && writes == 0, "Cancel leaves timing and paused state unchanged");

                c.ToggleRun();
                Wait(() => !c.Busy);
                menu = OpenIntervals(main);
                menu.Items["Interval30"].PerformClick();
                var due = lib.DeadlineUtc;
                Check(c.Running && writes == 1 && Math.Abs((due - DateTime.UtcNow).TotalMinutes - 30) < 0.1 &&
                    Library.Open(lib.Root).DeadlineUtc == due, "Running preset reschedules without an extra wallpaper write");
                OpenIntervals(main).Items["Interval30"].PerformClick();
                Check(lib.DeadlineUtc == due, "Choosing the current preset preserves the countdown");
                c.ToggleRun();
            }
        }
    }
}
