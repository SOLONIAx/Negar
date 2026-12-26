using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace Negar
{
    internal sealed class MixForm : NegarWindow
    {
        public List<string> Selected;
        public MixForm(List<string> current,Icon icon)
        {
            Text="Theme mix  ·  Negar";
            Icon=icon;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=MaximizeBox=MinimizeBox=false;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Segoe UI",10);
            BackColor=MainForm.Rail;
            ForeColor=MainForm.White;
            ClientSize=new Size(395,411);
            var accent=MainForm.Accent;
            Controls.Add(new Label {Text="Mix your themes",Font=new Font("Segoe UI Semibold",16),
                Bounds=new Rectangle(22,18,345,40)});
            Controls.Add(new Label {Text="Choose at least two themes to shuffle.",ForeColor=MainForm.Soft,
                Bounds=new Rectangle(24,60,345,28)});
            var go=new Button {Text="Preview mix",DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat,
                Bounds=new Rectangle(217,352,150,38),BackColor=accent,ForeColor=BackColor};
            var checks=new List<CheckBox>();
            foreach(string theme in Library.Themes.Skip(1))
            {
                var item=new CheckBox{Text=theme,Checked=current.Contains(theme),
                    Bounds=new Rectangle(28,92+checks.Count*28,330,27),FlatStyle=FlatStyle.Flat};
                item.CheckedChanged+=delegate{go.Enabled=checks.Count(c=>c.Checked)>=2;};
                checks.Add(item);
                Controls.Add(item);
            }
            go.Click+=delegate {Selected=checks.Where(c=>c.Checked).Select(c=>c.Text).ToList();};
            go.Enabled=checks.Count(c=>c.Checked)>=2;
            AcceptButton=go;
            go.FlatAppearance.BorderSize=0;
            go.FlatAppearance.MouseOverBackColor=MainForm.Highlight;
            Controls.Add(go);
            var cancel=new Button{Text="Cancel",FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(28,352,113,38),
                DialogResult=DialogResult.Cancel};
            cancel.BackColor=MainForm.PanelColor;
            cancel.FlatAppearance.BorderSize=0;
            cancel.FlatAppearance.MouseOverBackColor=MainForm.Line;
            Controls.Add(cancel);
            CancelButton=cancel;
        }
    }
}
