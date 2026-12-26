using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Negar
{
    // Keep native button keyboard, default action and accessibility semantics.
    internal class SoftButton : Button
    {
        public int Radius = 9;
        public string Symbol;
        public Color SurfaceColor = Color.Empty;
        bool hot, pressed;

        public SoftButton()
        {
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            BackColor=MainForm.PanelColor;
            ForeColor=MainForm.White;
            UseMnemonic=false;
            Cursor=Cursors.Hand;
            DoubleBuffered=true;
        }

        protected override void OnMouseEnter(EventArgs e){hot=true; Invalidate(); base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=pressed=false; Invalidate(); base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){pressed=true; Invalidate(); base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){pressed=false; Invalidate(); base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(SurfaceColor.IsEmpty ? (Parent==null?MainForm.Ink:Parent.BackColor) : SurfaceColor);
            float scale=g.DpiX/96f;
            int edge=Math.Max(1,(int)Math.Round(scale));
            var hover=FlatAppearance.MouseOverBackColor;
            var fill=!Enabled?MainForm.Rail:hot?(hover.IsEmpty?MainForm.Line:hover):BackColor;
            if(Enabled && pressed)fill=ControlPaint.Dark(fill,0.07f);
            var ink=Enabled?ForeColor:Color.FromArgb(123,150,178);
            MainForm.Box(g,new Rectangle(edge,edge,Width-edge*2,Height-edge*2),(int)(Radius*scale),fill,
                Focused && ShowFocusCues?MainForm.Lilac:Color.Transparent);
            int x=Padding.Left,offset=0;
            bool center=TextAlign!=ContentAlignment.MiddleLeft;
            if(!string.IsNullOrEmpty(Symbol))
            {
                int d=(int)(18*scale);
                offset=d+(Text.Length==0?0:(int)(9*scale));
                if(center) x=Math.Max(x,(Width-offset-TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding).Width)/2);
                MainForm.Glyph(g,Symbol,ink,x,(Height-d)/2,d);
                center=false;
            }
            MainForm.Write(g,Text,Font,ink,new Rectangle(x+offset,0,Math.Max(1,Width-Padding.Right-x-offset),Height),center);
        }
    }
}
