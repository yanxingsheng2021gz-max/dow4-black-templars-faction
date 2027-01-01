using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.GameCore.Services;
using KingArt.UI.DataBindingItems.InGameHud;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Obj=UnityEngine.Object;

namespace BlackTemplars;

// Private, non-navigable UGUI buttons. Tooltips never intercept a raycast.
internal static class VowHud
{
    private static readonly Color ink=new(.055f,.053f,.061f,.99f),coal=new(.12f,.115f,.12f,1),
        bone=new(.95f,.92f,.84f,1), brass=new(.69f,.50f,.23f,1),gold=new(1,.83f,.46f,1),red=new(.49f,.075f,.06f,1);
    private static GameObject? root;
    private static Font? font;
    private static RectTransform bar=null!,tip=null!;
    private static Text title=null!,body=null!,numbers=null!,status=null!;
    private static readonly Button[] buttons=new Button[4];
    private static readonly Image[] fills=new Image[4],lines=new Image[4];
    private static readonly Text[] labels=new Text[4],timers=new Text[4];
    private static Vows? shown;
    private static Rail rail;
    private static int down=-1;
    private static bool cjk;
    private static float chatUntil,nativeUntil,tipUntil;
    private static Il2CppStructArray<Vector3>? corners;

    internal static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(SelectedEntityContextMenuViewModel),"UpdateInfo",new[]{typeof(UpdateInfo)}),
            postfix:new HarmonyMethod(typeof(VowHud),nameof(Native)));
    }
    private static void Native(SelectedEntityContextMenuViewModel __instance)
    {
        if(shown==null||!Session.Active)return;
        try{
            if(__instance.Game?._battle?.Pointer!=Session.Battle?.Pointer)return;
            float now=Time.unscaledTime;
            if(__instance._inGameHudViewModel?.ChatModule?.ChatBoxSelect==true)chatUntil=now+.25f;
            if(__instance.ContextMenuTooltip is {Show:true} t){
                tipUntil=now+.12f;
                if(tip!=null)tip.gameObject.SetActive(false);
                Block(t.RectTransform,now,true);
            }
            if(__instance.StratagemModule is {IsVisible:true} strategies)Block(strategies.RectTransform,now,false);
        }catch(Exception){Hide();}
    }
    private static void Block(RectTransform? rect,float now,bool nativeTip)
    {
        if(rect==null||!rect.gameObject.activeInHierarchy)return;
        var c=rect.GetComponentInParent<Canvas>();
        if(c==null||!c.isActiveAndEnabled)return;
        var camera=c.renderMode==RenderMode.ScreenSpaceOverlay?null:c.worldCamera;
        var box=corners??=new Il2CppStructArray<Vector3>(4L);
        rect.GetWorldCorners(box);
        var lo=RectTransformUtility.WorldToScreenPoint(camera,box[0]);
        var hi=RectTransformUtility.WorldToScreenPoint(camera,box[2]);
        // On a narrow viewport a compact native panel can straddle the old
        // 43% cutoff. Exclude layout containers, not actual button overlaps.
        if(!nativeTip){
            bool compact=hi.x-lo.x<=Rail.Width*rail.Scale&&
                rail.Intersects(lo.x,lo.y,hi.x,hi.y,false);
            if((!compact&&lo.x<Screen.width*.43f)||lo.y<Screen.height*.11f||hi.y>Screen.height*.88f)return;
        }
        if(rail.Intersects(lo.x,lo.y,hi.x,hi.y,true))tipUntil=now+.12f;
        if(rail.Intersects(lo.x,lo.y,hi.x,hi.y,false)){nativeUntil=now+.12f;Hide();}
    }
    private static RectTransform New(RectTransform? parent,string name,float x,float y,int w,int h,params Il2CppSystem.Type[] components)
    {
        var types=new Il2CppReferenceArray<Il2CppSystem.Type>(components.Length+1);
        types[0]=Il2CppType.Of<RectTransform>();
        for(int i=0;i<components.Length;i++)types[i+1]=components[i];
        var go=new GameObject("BT."+name,types){layer=5};
        var r=go.GetComponent<RectTransform>();
        if(parent!=null)r.SetParent(parent,false);
        r.pivot=r.anchorMin=r.anchorMax=new Vector2(0,0);
        r.anchoredPosition=new Vector2(x,y);
        r.sizeDelta=new Vector2(w,h);
        return r;
    }
    private static Image Paint(RectTransform p,float x,float y,int w,int h,Color color,float angle=0)
    {
        var r=New(p,"Enamel",x,y,w,h,Il2CppType.Of<CanvasRenderer>(),Il2CppType.Of<Image>());
        var img=r.GetComponent<Image>();img.color=color;img.raycastTarget=false;
        if(angle!=0){
            r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=new Vector2(x+w*.5f,y+h*.5f);
            r.localEulerAngles=new Vector3(0,0,angle);
        }
        return img;
    }
    private static Text Label(RectTransform p,int x,int y,int w,int h,int size,Color color,bool center=false)
    {
        var r=New(p,"Label",x,y,w,h,Il2CppType.Of<CanvasRenderer>(),Il2CppType.Of<Text>());
        var t=r.GetComponent<Text>();
        t.font=font!;t.color=color;t.fontSize=size;t.raycastTarget=false;t.supportRichText=false;
        t.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;
        t.resizeTextForBestFit=true;t.resizeTextMinSize=size-3;t.resizeTextMaxSize=size;
        return t;
    }
    private static void Sigil(RectTransform p,int i)
    {
        if(i==0){
            for(int k=0;k<4;k++){
                float a=k*MathF.PI/2;
                for(int j=0;j<3;j++)Paint(p,39-(3+j*2)+MathF.Sin(a)*(3+j*4),41+MathF.Cos(a)*(3+j*4),6+j*4,5,bone,-90*k);
            }
            Paint(p,36,40,6,6,brass,45);
        }else if(i==2){
            Paint(p,28,41,22,14,bone);Paint(p,31,34,16,16,bone,45);
            Paint(p,31,42,16,11,red);Paint(p,34,37,10,10,red,45);
            Paint(p,38,38,2,14,gold);Paint(p,34,46,10,2,gold);
        }else if(i==1){
            foreach(int k in new[]{1,-1}){
                Paint(p,37+k*2,35,4,26,bone,-k*38);
                Paint(p,32-k*5,36,14,3,brass,-k*38);
                Paint(p,37-k*8,29,4,8,brass,-k*38);
            }
        }else{
            for(int j=0;j<2;j++){
                Paint(p,26,36+j*9,14,4,brass,-28);
                Paint(p,38,36+j*9,14,4,brass,28);
            }
            Paint(p,37,32,4,25,bone);Paint(p,36,31,6,6,bone,45);
        }
    }
    private static void Build()
    {
        cjk=false;
        foreach(string family in new[]{"Microsoft YaHei UI","SimHei","Microsoft YaHei","SimSun","Arial"}){
            var f=Font.CreateDynamicFontFromOSFont(family,18);
            if(f==null)continue;
            cjk=f.HasCharacter('誓')&&f.HasCharacter('巫');
            if(cjk||family=="Arial"){font=f;break;}
            Obj.Destroy(f);
        }
        if(font==null)throw new InvalidOperationException("No HUD font.");
        var canvas=New(null,"Vows",0,0,0,0,Il2CppType.Of<Canvas>(),Il2CppType.Of<GraphicRaycaster>());
        root=canvas.gameObject;root.SetActive(false);
        var surface=canvas.GetComponent<Canvas>();surface.renderMode=RenderMode.ScreenSpaceOverlay;surface.sortingOrder=25450;
        bar=New(canvas,"Rail",0,0,Rail.Width,Rail.Height);
        Paint(bar,0,0,Rail.Width,Rail.Height,ink);
        for(int i=0;i<4;i++){
            int k=i;
            var p=New(bar,"Vow"+i,i*Rail.Cell+2,3,Rail.Cell-4,Rail.Height-6,
                Il2CppType.Of<CanvasRenderer>(),Il2CppType.Of<Image>(),Il2CppType.Of<Button>());
            var b=buttons[i]=p.GetComponent<Button>();
            var edge=p.GetComponent<Image>();edge.color=brass;edge.raycastTarget=true;
            b.targetGraphic=edge;b.transition=Selectable.Transition.None;
            var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;
            if(i!=0)b.onClick.AddListener((UnityEngine.Events.UnityAction)(Action)(()=>Confirm(k)));
            fills[i]=Paint(p,1,1,76,62,coal);
            lines[i]=Paint(p,3,2,72,3,brass);
            Paint(p,3,25,72,1,brass);
            Sigil(p,i);
            labels[i]=Label(p,1,6,76,19,15,bone,true);
            var shade=Paint(p,1,26,76,37,new Color(.035f,.03f,.035f,.84f));
            timers[i]=Label(shade.rectTransform,0,0,76,37,17,bone,true);
        }
        tip=New(bar,"VowDetails",Rail.Width-Rail.TipWidth,Rail.Height+6,Rail.TipWidth,Rail.TipHeight);
        Paint(tip,0,0,Rail.TipWidth,Rail.TipHeight,brass);
        Paint(tip,1,1,Rail.TipWidth-2,Rail.TipHeight-2,ink);
        Paint(tip,2,117,4,35,red);
        title=Label(tip,15,116,450,36,19,gold);
        body=Label(tip,15,72,450,46,16,bone);
        numbers=Label(tip,15,30,450,43,16,gold);
        status=Label(tip,15,4,450,24,15,bone);
        tip.gameObject.SetActive(false);
    }
    private static bool Available()=>Session.Moving && Session.View!=null && Application.isFocused &&
        Time.unscaledTime>=Math.Max(chatUntil,nativeUntil)&&Mouse.current!=null&&EventSystem.current!=null;
    private static void Confirm(int hit)
    {
        try{
            if(hit==down&&root!=null&&root.activeSelf&&shown!=null&&shown==Session.Orders&&Available()&&
               Mouse.current.leftButton.wasReleasedThisFrame)shown.Request(hit);
        }catch(Exception e){Plugin.Warn("Vow input: "+e.Message);}
        finally{down=-1;}
    }
    private static void Put(Text target,string s){if(target.text!=s)target.text=s;}
    internal static void Update()
    {
        var orders=Session.Orders;
        if(shown!=orders)Clear();
        if(orders==null)return;
        if(!Available()){Hide();return;}
        var pos=Rail.Locate(Screen.width,Screen.height);
        if(pos.Scale==0){Hide();return;}
        if(root==null){Build();shown=orders;}
        if(rail!=pos){
            down=-1;rail=pos;
            bar.anchoredPosition=new Vector2(pos.Left,pos.Bottom);
            bar.localScale=new Vector3(pos.Scale,pos.Scale,1);
        }
        if(!root!.activeSelf)root.SetActive(true);
        var mouse=Mouse.current;
        var point=mouse.position.ReadValue();
        int hit=pos.Hit(point.x,point.y);
        if(mouse.leftButton.wasPressedThisFrame)down=hit;
        if(hit!=down||(!mouse.leftButton.isPressed&&!mouse.leftButton.wasReleasedThisFrame))down=-1;
        bool zh=cjk&&Plugin.Chinese;
        int cooldown=orders.Seconds;
        for(int i=0;i<4;i++){
            bool selected=i==0||i==orders.Active,enabled=i!=0&&!selected&&cooldown==0;
            buttons[i].interactable=enabled;
            fills[i].color=selected?red:i==hit?coal:ink;
            lines[i].color=selected?gold:enabled?brass:coal;
            var name=(zh?Captions.Zh:Captions.En)[i];
            Put(labels[i],name);
            bool waiting=!selected&&cooldown>0;
            var timer=timers[i].transform.parent.gameObject;
            if(timer.activeSelf!=waiting)timer.SetActive(waiting);
            if(waiting)Put(timers[i],cooldown+"s");
        }
        bool show=hit>=0 && Time.unscaledTime>=tipUntil;
        if(tip.gameObject.activeSelf!=show)tip.gameObject.SetActive(show);
        if(!show)return;
        Put(title,(zh?Captions.Chinese:Captions.English)[hit]);
        Put(body,(zh?Captions.DetailZh:Captions.DetailEn)[hit]);
        Put(numbers,(zh?Captions.StatsZh:Captions.StatsEn)[hit]);
        Put(status,hit==0?(zh?"常驻被动":"Permanent passive"):hit==orders.Active?(zh?"当前誓言":"Active vow"):
            cooldown>0?(zh?"切换冷却  ":"Switch cooldown  ")+cooldown+"s":
            (zh?$"可立誓  /  切换冷却 {Vows.Cooldown} 秒":$"Ready  /  {Vows.Cooldown}s switch cooldown"));
    }
    private static void Hide(){down=-1;if(root!=null&&root.activeSelf)root.SetActive(false);}
    internal static void Clear()
    {
        Hide();shown=null;rail=default;
        if(root!=null)Obj.Destroy(root);
        if(font!=null)Obj.Destroy(font);
        root=null;font=null;chatUntil=tipUntil=nativeUntil=0;
    }
}
