using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Negar
{
    // Use the system caption and its native hit testing, menus, keyboard and snap support.
    internal class NegarWindow : Form
    {
        internal static readonly Color CaptionInk=Color.FromArgb(5,11,20);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int bytes);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if(SystemInformation.HighContrast) return;
            try
            {
                int dark=1, background=ColorTranslator.ToWin32(CaptionInk),
                    text=ColorTranslator.ToWin32(MainForm.White),
                    border=ColorTranslator.ToWin32(MainForm.Line);
                if(DwmSetWindowAttribute(Handle,20,ref dark,4)!=0)
                    DwmSetWindowAttribute(Handle,19,ref dark,4);
                // Older shells ignore the Windows 11 color attributes.
                DwmSetWindowAttribute(Handle,35,ref background,4);
                DwmSetWindowAttribute(Handle,36,ref text,4);
                DwmSetWindowAttribute(Handle,34,ref border,4);
            }
            catch(DllNotFoundException) {}
            catch(EntryPointNotFoundException) {}
        }
    }
}
