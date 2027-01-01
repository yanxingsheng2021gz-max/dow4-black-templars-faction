using System;
using Assets.Code.Gameplay.Puppet;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.UI;
using UnityEngine;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

// This is a projection of a circle on the caster's horizontal ground plane.
// No indicator-pool entries, input targets, shared materials or gameplay VFX.
internal static class WrathFx
{
    private const float Duration=18f,Wave=.85f;
    private const int Steps=128,Rails=5,CrossSize=16,Medal=CrossSize*2+1,Count=Steps*Rails+4*Medal;
    private static Ring? live;
    private static bool warned;

    private static bool Centre(BattleView view,int caster,out Vector3 point)
    {
        point=default;
        var side=view.LocalPlayerBattleSlotId;
        var actors=view.EntitySystemActor;
        if(Session.Slot<=0||(int)side!=Session.Slot||actors==null||
           !actors.TryGetActor(caster,out var unit)||unit==null||unit.EntityId!=caster||
           unit.BattleSlotId!=side||unit.Identifier!="unit_spm_termcptuniq_default")return false;
        var spatial=VisualOverlayLayer.EntityService?.SpatialService??
            RunAndGunVisualPuppet.PuppetFactory?.EntityService?.SpatialService;
        if(spatial==null||!spatial.TryGetFloorPosition(caster,out point))return false;
        return float.IsFinite(point.x)&&float.IsFinite(point.y)&&float.IsFinite(point.z);
    }

    internal static void Tick()
    {
        try{
            if(!Session.Active||!Session.WrathActive||Session.View is not {} view){Clear();return;}
            int caster=Wrath.Caster;
            float left=Wrath.Remaining;
            if(caster<=0||!(left>0&&left<=Duration)){Clear();return;}
            if(live!=null&&(live.View!=view.Pointer||live.Caster!=caster||live.Slot!=Session.Slot))Clear();
            if(warned)return;
            if(!Centre(view,caster,out var centre)){live?.Hide();return;}
            var camera=VisualOverlayLayer.CameraManager?.MainCamera??Camera.main;
            if(camera==null||!camera.isActiveAndEnabled){live?.Hide();return;}
            if(live==null){
                live=new Ring(view.Pointer,caster,Session.Slot);
                live.Create();
            }
            if(!Session.WrathActive||Wrath.Caster!=caster){Clear();return;}
            live.Draw(camera,centre,left);
        }catch(Exception e){
            Clear();
            warned=true;
            Plugin.Warn("[BT Wrath FX] unavailable for this cast: "+e.GetBaseException().Message);
        }
    }

    internal static void Clear()
    {
        var ring=live;
        live=null;warned=false;
        if(ring==null)return;
        try{ring.Hide();}catch(Exception){}
        try{if(ring.Unparented!=null)Obj.Destroy(ring.Unparented);}catch(Exception){}
        try{if(ring.Root!=null)Obj.Destroy(ring.Root);}catch(Exception){}
        try{if(ring.Shape!=null)Obj.Destroy(ring.Shape);}catch(Exception){}
    }

    private sealed class Ring
    {
        internal readonly IntPtr View;
        internal readonly int Caster,Slot;
        internal GameObject? Root,Unparented;
        internal Mesh? Shape;
        private CanvasRenderer screen=null!;
        private readonly Il2CppStructArray<Vector3> vertices=new(Count);
        private readonly Il2CppStructArray<Color32> colors=new(Count);
        private readonly Vector2[] circle=new Vector2[Steps],projected=new Vector2[Steps];
        private bool visible,drawn;

        internal Ring(IntPtr view,int caster,int slot)
        {
            View=view;Caster=caster;Slot=slot;
            for(int i=0;i<Steps;i++){
                float a=i*(MathF.PI*2/Steps);
                circle[i]=new Vector2{x=MathF.Cos(a),y=MathF.Sin(a)};
            }
        }

        internal void Create()
        {
            var material=Canvas.GetDefaultCanvasMaterial();
            if(material==null)throw new InvalidOperationException("Missing canvas material.");
            var types=new Il2CppReferenceArray<Il2CppSystem.Type>(2);
            types[0]=Il2CppType.Of<RectTransform>();
            types[1]=Il2CppType.Of<Canvas>();
            Root=new GameObject("BT.Wrath.Ground",types);
            Root.layer=5;
            var canvas=Root.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=-32000;
            canvas.scaleFactor=1;
            types[1]=Il2CppType.Of<CanvasRenderer>();
            var child=Unparented=new GameObject("BT.Wrath.Ring",types);
            child.layer=5;
            var rect=child.GetComponent<RectTransform>();
            rect.SetParent(Root.transform,false);
            Unparented=null;
            rect.pivot=rect.anchorMin=new Vector2(0,0);
            rect.anchorMax=new Vector2(1,1);
            rect.anchoredPosition=rect.sizeDelta=new Vector2(0,0);
            screen=child.GetComponent<CanvasRenderer>();
            screen.materialCount=1;
            screen.SetMaterial(material,0);
            screen.SetTexture(Texture2D.whiteTexture);
            screen.SetColor(new Color(1,1,1,1));
            Shape=new Mesh();
            Shape.name="BT.Wrath.Projection";
            Shape.MarkDynamic();
            Shape.vertices=vertices;
            Shape.colors32=colors;
            Shape.uv=new Il2CppStructArray<Vector2>(Count);
            Shape.triangles=new Il2CppStructArray<int>(Topology());
        }

        internal void Hide()
        {
            if(!visible)return;
            if(screen!=null)screen.cull=true;
            visible=false;
        }

        private static int[] Topology()
        {
            int n=0;
            int[] triangles=new int[(Steps*(Rails-1)*2+4*CrossSize*3)*3];
            void Tri(int a,int b,int c){triangles[n++]=a;triangles[n++]=b;triangles[n++]=c;}
            void Quad(int a,int b,int c,int d){Tri(a,b,c);Tri(a,c,d);}
            for(int i=0;i<Steps;i++)
                for(int j=0;j<Rails-1;j++){
                    int a=i*Rails+j,b=((i+1)%Steps)*Rails+j;
                    Quad(a,b,b+1,a+1);
                }
            for(int m=0;m<4;m++){
                int centre=Steps*Rails+m*Medal;
                for(int i=0;i<CrossSize;i++){
                    int a=centre+1+i,b=centre+1+(i+1)%CrossSize;
                    Tri(centre,a,b);
                    Quad(a,b,b+CrossSize,a+CrossSize);
                }
            }
            return triangles;
        }

        // One view-projection read per frame. The crest and stroke are in
        // pixels, while their centreline always follows the game-space radius.
        private bool Project(Camera camera,Vector3 p,float radius)
        {
            var clip=camera.projectionMatrix*camera.worldToCameraMatrix;
            var rect=camera.pixelRect;
            float hw=rect.width*.5f,hh=rect.height*.5f,x0=rect.x,y0=rect.y;
            if(!(hw>0&&hh>0))return false;
            float minX=float.PositiveInfinity,minY=minX,maxX=float.NegativeInfinity,maxY=maxX;
            for(int i=0;i<Steps;i++){
                float x=p.x+radius*circle[i].x,z=p.z+radius*circle[i].y;
                float w=clip.m30*x+clip.m31*p.y+clip.m32*z+clip.m33;
                if(!(w>.01f))return false;
                float u=(clip.m00*x+clip.m01*p.y+clip.m02*z+clip.m03)/w;
                float v=(clip.m10*x+clip.m11*p.y+clip.m12*z+clip.m13)/w;
                if(!float.IsFinite(u)||!float.IsFinite(v)||MathF.Abs(u)>16||MathF.Abs(v)>16)return false;
                projected[i]=new Vector2{x=x0+(1+u)*hw,y=y0+(1+v)*hh};
                minX=MathF.Min(minX,u);minY=MathF.Min(minY,v);maxX=MathF.Max(maxX,u);maxY=MathF.Max(maxY,v);
            }
            return minX<1&&maxX>-1&&minY<1&&maxY>-1;
        }

        // The generated Unity struct constructors are native invocations.
        // Plain field stores keep the entire vertex loop in managed code.
        private static Vector3 Pixel(float x,float y)=>new(){x=x,y=y};
        private static Color32 Ink(byte red,byte green,byte blue,byte alpha)=>
            new(){r=red,g=green,b=blue,a=alpha};

        internal void Draw(Camera camera,Vector3 centre,float left)
        {
            float elapsed=Duration-left;
            float t=Math.Clamp(elapsed/Wave,0f,1f);
            float radius=CombatRules.WrathRadius*t*(2-t);
            if(radius<.01f||!Project(camera,centre,radius)){Hide();return;}
            float pulse=1-Math.Clamp((elapsed-Wave)/.48f,0f,1f);
            float opacity=(.44f+.54f*pulse)*MathF.Min(1,left/.7f);
            float scale=Math.Clamp(Screen.height/1200f,.8f,1.75f);
            float core=(.85f+1.1f*pulse)*scale;
            float halo=(2.8f+7*pulse)*scale;
            var pos=vertices.AsSpan();
            var ink=colors.AsSpan();
            var light=Ink(255,222,144,(byte)(255*opacity));
            var gold=Ink(249,171,48,(byte)(165*opacity));
            var soft=Ink(235,121,22,0);
            for(int i=0;i<Steps;i++){
                var prev=projected[(i+Steps-1)%Steps];
                var next=projected[(i+1)%Steps];
                float dx=next.y-prev.y,dy=prev.x-next.x;
                float mag=MathF.Sqrt(dx*dx+dy*dy);
                if(mag<.001f){Hide();return;}
                dx/=mag;dy/=mag;
                int k=i*Rails;
                var c=projected[i];
                pos[k]=Pixel(c.x-halo*dx,c.y-halo*dy);
                pos[k+1]=Pixel(c.x-core*dx,c.y-core*dy);
                pos[k+2]=Pixel(c.x,c.y);
                pos[k+3]=Pixel(c.x+core*dx,c.y+core*dy);
                pos[k+4]=Pixel(c.x+halo*dx,c.y+halo*dy);
                ink[k]=ink[k+4]=soft;
                ink[k+1]=ink[k+3]=gold;
                ink[k+2]=light;
            }
            // Four black crosses with a thin gilt rim, one at each cardinal.
            float mark=scale*7*Math.Clamp((t-.6f)*2.5f,0,1);
            var black=Ink(20,17,12,(byte)(225*opacity));
            for(int j=0;j<4;j++){
                var c=projected[j*(Steps/4)];
                int k=Steps*Rails+j*Medal;
                pos[k]=Pixel(c.x,c.y);ink[k]=black;
                for(int i=0;i<CrossSize;i++){
                    var d=circle[i*(Steps/CrossSize)];
                    float size=mark*((i%4) switch{0=>.74f,2=>.43f,_=>1f});
                    pos[k+i+1]=Pixel(c.x+d.x*size*.78f,c.y+d.y*size*.78f);
                    pos[k+i+1+CrossSize]=Pixel(c.x+d.x*size,c.y+d.y*size);
                    ink[k+i+1]=black;ink[k+i+1+CrossSize]=light;
                }
            }
            if(Shape==null||screen==null)throw new InvalidOperationException("Canvas destroyed.");
            Shape.vertices=vertices;Shape.colors32=colors;Shape.RecalculateBounds();
            screen.SetMesh(Shape);
            if(!visible){screen.cull=false;visible=true;}
            if(!drawn){
                drawn=true;
                Plugin.Info($"[BT Wrath FX] local slot={Slot} caster={Caster}, radius={CombatRules.WrathRadius}, ground ring submitted.");
            }
        }
    }
}
