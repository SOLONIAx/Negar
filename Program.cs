using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading;
using System.Reflection;

[assembly: AssemblyTitle("Negar")]
[assembly: AssemblyProduct("Negar")]
[assembly: AssemblyDescription("A personal desktop photo gallery and wallpaper timer")]
[assembly: AssemblyVersion("2.6.0.0")]
[assembly: AssemblyFileVersion("2.6.0.0")]

namespace Negar
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool owner;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Negar-Show-830989b5",out owner))
            {
                if(!owner){signal.Set();return;}
                try
                {
                    var library=Upgrade.Open(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                    using(var app=new TrayApp(library,signal,args.Length>0 && args[0]=="--tray"))
                        Application.Run(app);
                }
                catch(Exception error)
                {
                    MessageBox.Show("Could not start Negar. Check local storage and folder access.\n\n"+error.Message,
                        "Negar",MessageBoxButtons.OK,MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        readonly Controller c;
        readonly MainForm window;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly RegisteredWaitHandle showRequest;
        bool hinted,closing;
        public TrayApp(Library lib,EventWaitHandle signal,bool hidden,Controller testController=null)
        {
            c=testController??new Controller(lib,Desktop.Apply);
            window=new MainForm(c);
            var handle=window.Handle;
            window.FormClosing+=delegate(object sender,FormClosingEventArgs e)
            {
                if(e.CloseReason!=CloseReason.UserClosing || closing) return;
                e.Cancel=true;
                window.Hide();
                if(!hinted)
                {
                    hinted=true;
                    tray.ShowBalloonTip(3000,"Negar","Right-click the tray icon for controls or Exit.",ToolTipIcon.Info);
                }
            };
            menu=new ContextMenuStrip();
            if(!SystemInformation.HighContrast)
            {
                menu.ShowImageMargin=false;
                menu.Renderer=new ToolStripProfessionalRenderer(new TrayColors());
                menu.BackColor=Negar.MainForm.Rail;
                menu.ForeColor=Negar.MainForm.White;
            }
            var open=menu.Items.Add("Open Negar",null,delegate{ShowWindow();});
            open.Font=new Font(menu.Font,FontStyle.Bold);
            menu.Items.Add(new ToolStripSeparator());
            var toggle=menu.Items.Add("Start rotation",null,delegate{c.ToggleRun();});
            var next=menu.Items.Add("Set next wallpaper",null,delegate{c.NextOnDesktop();});
            var favorite=menu.Items.Add("Save to Favorites",null,delegate{c.ToggleFavorite();});
            var gallery=menu.Items.Add("Gallery",null,delegate{ShowWindow();c.Gallery();});
            var favorites=menu.Items.Add("Favorites",null,delegate{ShowWindow();c.Select("Favorites");});
            var settings=menu.Items.Add("Settings",null,delegate{ShowWindow();c.Settings();});
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit",null,delegate{closing=true;ExitThread();});
            menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e)
            {
                e.Cancel=!window.Enabled;
                toggle.Text=c.Running?"Pause rotation":"Start rotation now";
                toggle.Enabled=c.Running || !c.Busy;
                next.Enabled=!c.Busy;
                gallery.Enabled=favorites.Enabled=settings.Enabled=c.CanBrowse;
                favorite.Enabled=!c.Busy && c.Current!=null;
                favorite.Text=c.Favorite?"Remove preview from Favorites":"Save preview to Favorites";
            };
            tray=new NotifyIcon{Icon=c.TrayIcon,Visible=testController==null,ContextMenuStrip=menu,Text="Negar"};
            tray.DoubleClick+=delegate{ShowWindow();};
            showRequest=ThreadPool.RegisterWaitForSingleObject(signal,delegate
            {
                try {window.BeginInvoke(new Action(ShowWindow));} catch(InvalidOperationException){}
            },null,Timeout.Infinite,false);
            if(!hidden) ShowWindow();
            window.BeginInvoke(new Action(c.Initialize));
        }
        void ShowWindow()
        {
            if(closing || !window.Enabled) return;
            window.Show();
            if(window.WindowState==FormWindowState.Minimized) window.WindowState=FormWindowState.Normal;
            window.Activate();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                closing=true;
                showRequest.Unregister(null);
                tray.Visible=false;
                tray.Dispose();
                menu.Dispose();
                window.Dispose();
                c.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
