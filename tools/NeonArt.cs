using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

// Original landscapes rendered directly at 5K, with a quiet left edge for desktop icons.
class NeonArt
{
    static Graphics g;
    static Random rng;
    static Color C(string code,int alpha=255){return Color.FromArgb(alpha,ColorTranslator.FromHtml("#"+code));}
    static float R(float a,float b){return a+(b-a)*(float)rng.NextDouble();}
    static void Rect(string c,float x,float y,float w,float h,int a=255)
    {using(var b=new SolidBrush(C(c,a)))g.FillRectangle(b,x,y,w,h);}
    static void Dot(string c,float x,float y,float radius,int a=255)
    {using(var b=new SolidBrush(C(c,a)))g.FillEllipse(b,x-radius,y-radius,radius*2,radius*2);}
    static void Line(string c,float x,float y,float u,float v,float width=1,int a=255)
    {using(var p=new Pen(C(c,a),width))g.DrawLine(p,x,y,u,v);}
    static void Poly(string c,params float[] xy)
    {
        var points=new PointF[xy.Length/2];
        for(int i=0;i<points.Length;i++)points[i]=new PointF(xy[i*2],xy[i*2+1]);
        using(var b=new SolidBrush(C(c)))g.FillPolygon(b,points);
    }
    static void Fade(string from,string to,float top,float bottom)
    {
        using(var b=new LinearGradientBrush(new PointF(0,top-1),new PointF(0,bottom+1),C(from),C(to)))
            g.FillRectangle(b,0,top,1600,bottom-top);
    }
    static void Glow(string color,float x,float y,float radius,int alpha)
    {
        using(var path=new GraphicsPath()){
            path.AddEllipse(x-radius,y-radius,radius*2,radius*2);
            using(var b=new PathGradientBrush(path)){
                b.CenterColor=C(color,alpha); b.SurroundColors=new[]{C(color,0)};
                b.Blend=new Blend{Positions=new[]{0f,.3f,.6f,1f},Factors=new[]{0f,.08f,.42f,1f}};
                g.FillPath(b,path);
            }
        }
    }
    static void Stars(int count,float height)
    {
        for(int i=0;i<count;i++){
            float x=R(0,1600),y=R(0,height),s=R(.13f,.87f);
            Dot("fff8ff",x,y,s,rng.Next(55,210));
            if(i%70==0){Glow("c2dfff",x,y,9,180);Line("ecfaff",x-3,y,x+3,y,.48f);Line("ecfaff",x,y-4,x,y+4,.48f);}
        }
    }
    static void Hills(string color,float y,float height,int seed,bool trees)
    {
        float last=0;
        for(int i=-2;i<1603;i+=2){
            float z=(float)(y+height*(.45*Math.Sin(i*.007+seed)+.3*Math.Sin(i*.014-seed)+.08*Math.Cos(i*.038)+.025*Math.Sin(i*.09)) +R(-1,1));
            if(i>=0)Poly(color,i-2.5f,last,i+.3f,z,i+.3f,902,i-2.5f,902);
            last=z;
            if(trees && i%4==0)Pine(color,i,z+4,R(6,27));
        }
    }
    static void Pine(string c,float x,float y,float h)
    {
        Line(c,x,y,x,y-h,h*.022f);
        for(int i=1;i<=9;i++){
            float u=y-h+h*i*.1f, w=h*(i+3)*.013f;
            Poly(c,x,u-h*.19f,x-w*R(.7f,1.08f),u,x,u-h*.04f,x+w*R(.7f,1.15f),u);
        }
    }
    static void Metropolis()
    {
        Fade("100f37","441770",0,340);Fade("441770","ff678e",340,622);
        Glow("ff4a99",1010,392,500,174);Stars(850,420);
        Dot("ffd19c",1010,382,147);
        for(int i=0;i<18;i++)Rect("fa6195",857,384+i*8,305,1+i*.36f);
        for(int i=0;i<260;i++){
            float x=R(0,1600),y=R(270,540);
            Line("fb97ca",x,y,x+R(2,98),y,R(.25f,1.7f),rng.Next(12,60));
        }
        string[] colors={"874385","503375","32215d","19183e","10112f"};
        for(int layer=0;layer<5;layer++)
        {
            for(float x=-4;x<1600;){
                float w=R(8,30)+layer*7,y=R(414,538)+layer*37-180*Math.Abs(x-960)/960;
                if(x>1190 || x<565)y-=R(0,115);
                if(layer==3 && (x>1150 || x<680) && rng.Next(4)==1)y-=R(85,240);
                string color=colors[layer];
                Rect(color,x,y,w,904-y);Rect(color,x+w*.2f,y-9,w*.65f,10);
                if(rng.Next(3)==0){
                    float pole=R(15,100);Line(color,x+6,y,x+6,y-pole,1.6f);
                    Dot("ffa9bb",x+6,y-pole,1.2f); Glow("ff329b",x+6,y-pole,10,166);
                }
                Rect("0b123a",x,y,w*.2f,900-y,68);
                string light=rng.Next(3)==0?"5afaff":rng.Next(2)==0?"ff569f":"b598ff";
                if(layer>0 && x>280){
                    for(float k=y+6;k<715;k+=4+layer)
                        if(rng.Next(4)!=0)for(float j=x+3;j<x+w-4;j+=4+layer)
                            if(rng.Next(4)==0)Rect(light,j,k,layer+1,1.3f,rng.Next(50,174));
                    if(rng.Next(4)==0){
                        float l=R(15,96);
                        Rect(light,x+w-3,y,2,l);Glow(light,x+w-2,y+l/2,50,53);
                    }
                }
                x+=w-.6f;
            }
        }
        Glow("b537ff",870,638,420,120);
        // Elevated roadway and streaming headlamps.
        Poly("080c25",0,685,1600,555,1600,595,0,751);
        for(int i=0;i<4;i++){
            float x=235+i*440;
            Rect("080c25",x,699-x*.095f,38,367);
            Poly("080c25",x-70,701-x*.095f,x+95,681-x*.095f,x+16,779-x*.095f);
        }
        Line("ef459e",0,685,1600,555,3);Line("22deff",0,693,1600,563,1.6f);
        for(int i=0;i<25;i++){
            float x=R(20,1550),w=R(16,190),y=R(673,684)-x*.08125f;
            Line(i%3==0?"67fdff":"ffcfa5",x,y,x+w,y-w*.08125f,1,190);
        }
        Rect("080b20",0,806,1600,100);
        for(int i=0;i<25;i++){float x=R(0,1600);Rect("080b20",x,R(719,802),R(40,123),137);}
        using(var shade=new LinearGradientBrush(new Point(0,0),new Point(749,0),C("060c22",235),C("060c22",0)))g.FillRectangle(shade,0,0,748,900);
    }
    static void Lake()
    {
        Fade("141d52","7588dc",0,320);Fade("7588dc","ffd1a2",320,612);
        Stars(390,304);Glow("ffb890",1080,463,488,176);
        Dot("fff9d5",1080,463,64);
        for(int i=0;i<49;i++){
            float x=R(0,1600),y=R(128,455);
            for(int j=0;j<12;j++){
                float xx=x+R(-50,90),yy=y+R(-3,4);
                Line("ffe8dd",xx,yy,xx+R(12,107),yy,R(.4f,3.8f),rng.Next(30,83));
            }
        }
        Hills("8075b3",560,50,4,false);Hills("5c619a",584,72,8,false);
        Hills("3a497c",603,68,6,true);
        Fade("efa7a1","233f78",613,900);
        for(int i=0;i<1800;i++){
            float x=R(0,1600),y=R(616,900);
            float w=R(3,56);
            Line(Math.Abs(x-1075)<R(1,110)?"ffdd9c":"333b7c",x,y,x+w,y,R(.25f,2),rng.Next(15,137));
        }
        // Hillside railway, overhead catenary and an illuminated local train.
        Poly("141e44",0,476,190,513,411,634,713,699,1042,879,1042,910,0,910);
        for(int i=0;i<125;i++){float x=R(0,735);Pine("141e44",x,521+x*.31f,R(68,207));}
        Rect("101839",0,688,1600,17);
        for(int i=0;i<10;i++){float x=i*190;Rect("101839",x,701,17,210);Poly("101839",x-40,704,x+55,704,x+9,734);}
        for(int i=0;i<3;i++){
            float x=894+i*169;
            Rect("20274d",x,637,166,50);Rect("e68379",x,641,166,5);
            Rect("c3546c",x,673,166,4);Rect("1b2647",x+24,633,39,5);
            for(int j=0;j<8;j++){Rect("ffd291",x+6+j*20,650,14,15);Line("7a5067",x+6+j*20,654,x+20+j*20,654,.6f);}
            Glow("ffba6b",x+80,656,90,84);
        }
        Glow("fff7a4",1403,673,48,236);
        for(int j=0;j<7;j++){
            float x=j*276+40;
            Rect("192042",x,484,5,205);Rect("192042",x-23,501,53,4);
            for(int k=0;k<3;k++){
                float y=497+k*14;
                using(var p=new Pen(C("24274d"),1.1f))g.DrawBezier(p,x,y,x+96,y+40,x+190,y+39,x+276,y);
            }
        }
        Hills("091531",875,82,3,true);
        for(int i=0;i<24;i++){float x=R(10,457);Pine("0b1633",x,757,R(120,452));}
        for(int j=0;j<19;j++){float x=R(916,1275),y=R(232,350);Line("262848",x-6,y-2,x,y+1,1);Line("262848",x,y+1,x+6,y-3,1);}
    }
    static void Portal()
    {
        Fade("080e2b","504e9e",0,429);Fade("504e9e","83ffef",429,810);
        Stars(1370,574);Glow("99edff",1028,357,450,148);
        Dot("d0fffc",1028,349,168);Dot("6d72be",1008,325,151);
        Glow("ff9af8",895,268,285,70);
        for(int i=0;i<4;i++)Hills(new[]{"585598","484684","343670","272853"}[i],500+70*i,147-i*13,i+7,false);
        Rect("111330",0,762,1600,157);
        for(int j=0;j<4;j++){
            float x=710+j*211;
            float y=R(535,624);
            Poly("171b3d",x-32,y,x+32,y,x+9,y+96,x-12,y+133);
            Rect("282a58",x-34,y-4,69,6);
            Rect("141839",x-4,y-64,7,61);Dot("bbfaff",x,y-68,3);Glow("5ef9ff",x,y-68,40,208);
        }
        // The gateway floats above a staircase cut into dark rock.
        for(int i=0;i<28;i++){
            float y=642+i*9,w=58+i*i*.49f;
            Rect("101735",1028-w,y,w*2,10);Rect("5669ab",1028-w,y,w*2,1.25f,226-i*6);
        }
        for(int side=-1;side<=1;side+=2){
            float x=1028+side*92;
            Poly("11183a",x-20,645,x-13,431,x,388,x+13,431,x+20,645);
            Line("85ffff",x,442,x,584,2.4f);
            for(int i=0;i<5;i++)Rect("16183a",x-29,610+i*7,58,4);
            Glow("42efff",x,494,62,132);
        }
        Glow("5bfffa",1028,544,115,190);
        Poly("e3ffff",1028,462,1055,523,1028,584,1001,523);
        Poly("5d94df",1028,490,1044,523,1028,556,1012,523);
        for(int i=0;i<2;i++){
            for(int j=0;j<63;j++){
                float x=i==0?R(0,790):R(1280,1600);
                Pine("0b112b",x,830,R(88,410));
            }
        }
        Poly("080e27",0,642,514,724,865,902,0,902);
        Poly("080e27",1137,902,1600,690,1600,902);
        for(int i=0;i<106;i++){
            float x=R(480,1530),y=R(445,891);
            Glow("79ffee",x,y,8,105);Dot("acfffb",x,y,R(.4f,1.6f));
        }
    }
    static void Main()
    {
        for(int i=0;i<3;i++){
            string output="bin/neon"+i+".jpg";
            rng=new Random(8733+i);
            using(var b=new Bitmap(5120,2880,PixelFormat.Format24bppRgb))
            using(g=Graphics.FromImage(b)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(3.2f,3.2f);
                if(i==0)Metropolis();else if(i==1)Lake();else Portal();
                g.Flush();
                using(var p=new EncoderParameters(1)){
                    p.Param[0]=new EncoderParameter(Encoder.Quality,97L);
                    b.Save(output,ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg"),p);
                }
            }
        }
    }
}
