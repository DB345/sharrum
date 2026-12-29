using Godot;

namespace Meridian.Client.Ui;

/// <summary>Procedural illustration for the world trade desk. All coordinates are in local panel space.</summary>
public partial class Harbour : Control
{
    public bool Emergency {get;set;}
    private float _time;
    public override void _Process(double delta)
    {
        if(!IsVisibleInTree())return;
        _time+=(float)delta;
        QueueRedraw();
    }
    public override void _Draw()
    {
        float w=Size.X,h=Size.Y;
        if(w<8||h<8)return;
        Color ink=UiTheme.HarbourBlue12,dusk=(Emergency?UiTheme.HarbourOrange41:UiTheme.HarbourBlue36),glow=(Emergency?UiTheme.HarbourOchre69:UiTheme.HarbourOchre74);
        float y=h*.68f;
        void Line(float x,float a,float x2,float b,Color color,float width=1)=>DrawLine(new(x,a),new(x2,b),color,width,true);
        void Rect(float x,float a,float width,float height,Color color)=>DrawRect(new Rect2(x,a,width,height),color);
        void Hull(Vector2[] points,Color color)=>DrawColoredPolygon(points,color);
        for(int i=0;i<40;i++)
        {
            float depth=i/40f;
            Rect(0,h*depth,w,h/40+1,depth<.68f?ink.Lerp(dusk,depth*1.45f).Lerp(glow,depth*depth*1.65f):dusk.Lerp(ink,(depth-.62f)*2.7f));
        }
        float cx=w*.73f;
        for(int i=6;i>0;i--) DrawCircle(new(cx,y-18),16+i*8,new Color(glow,.033f));
        DrawCircle(new(cx,y-18),17,UiTheme.HarbourGold83);
        for(int i=0;i<24;i++)
        {
            float x=(i*109+_time*(1+i%3))%(w+90)-90;
            Rect(x,6+i*13%44,23+i*31%76,1+i%3,new Color(ink,.08f));
        }
        for(int i=0;i<66;i++)
        {
            float x=w*(.22f+i*.012f),height=(i*23%17+7)*(.7f+.22f*Mathf.Sin(i));
            Rect(x,y-height,15,height,ink.Lerp(dusk,.33f));
        }
        for(int i=0;i<4;i++)
        {
            float x=w-32-i*39,top=y-28-i%3*5;
            Rect(x-4,top,8,y-top,ink);
            Rect(x-6,top+4,13,7,ink);Line(x,top-12,x,top,ink,3);
            Line(x-29,top-5,x+13,top+4,ink,2);
            Line(x-29,top-5,x,top-12,ink);
            Line(x-23,top-3,x-23,top+11,ink);
            Line(x,top-12,x+13,top+4,ink);
            Line(x,top+10,x-11,y,ink,3);
            DrawCircle(new(x,top-12),1.6f,new Color(glow,.7f+.3f*Mathf.Cos(_time*2+i)));
        }
        Rect(0,y,w,2,ink);
        for(int i=0;i<54;i++)
        {
            float phase=i*19+_time;
            float x=cx+Mathf.Sin(phase)*(.7f+i*.62f);
            Rect(x-9,y+3+i*3%(int)Mathf.Max(1,h-y-3),4+i*13%31,1,new Color(glow,.28f));
        }
        float sx=w*.59f+Mathf.Sin(_time*.13f)*24,sy=y+13+Mathf.Sin(_time)*.55f;
        Hull([new(sx-79,sy-15),new(sx+80,sy-15),new(sx+64,sy),new(sx-71,sy)],ink);
        Rect(sx-63,sy-30,23,15,ink);
        Rect(sx-66,sy-32,27,4,ink);
        Rect(sx-63,sy-29,18,2,glow);
        Line(sx-55,sy-31,sx-55,sy-43,ink,2);
        for(int j=0;j<6;j++)
        {
            float x=sx-30+16*j;
            Rect(x,sy-22,15,7,ink);
            if(j>0 && j<5)Rect(x,sy-28,15,5,ink);
        }
        Line(sx+60,sy-15,sx+60,sy-34,ink,2);
        Line(sx-100,sy+2,sx+64,sy+2,new Color(glow,.42f));
        for(int i=0;i<70;i++)Rect(w*i/100,0,w/100+1,h,new Color(ink,Mathf.Clamp(1.5f-i/43f,0,1)));
        Rect(0,h-2,w,2,new Color(glow,.52f));
    }
}
