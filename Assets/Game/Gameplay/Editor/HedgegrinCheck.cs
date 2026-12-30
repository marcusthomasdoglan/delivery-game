using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Netcode;
using DeliveryGame.Gameplay;
using Object=UnityEngine.Object;

[InitializeOnLoad, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class HedgegrinCheck
{
    const string Key="Hedgegrin.Check";
    static int phase;
    static double start;
    static Transform root;
    static FirstPersonPlayer player;
    static Vector3 home, toward;
    static HedgegrinAmbush ambush;
    static HedgegrinCheck()
    {
        if(SessionState.GetBool(Key,false)) EditorApplication.update+=Tick;
    }
    public static void Begin()
    {
        EditorSceneManager.OpenScene("Assets/Game/Scenes/RainforestCoop.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.update+=Tick;
        EditorApplication.EnterPlaymode();
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Key,false);
        EditorApplication.update-=Tick;
        EditorApplication.Exit(code);
    }
    static void Tick()
    {
        if(!Application.isPlaying || !EditorApplication.isPlaying || Time.frameCount<5)return;
        try {
            if(phase==0){
                ShaderUtil.allowAsyncCompilation=false;
                Time.captureFramerate=30;
                ambush=Object.FindAnyObjectByType<HedgegrinAmbush>();
                typeof(CoopSession).GetMethod("StartSession",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                    .Invoke(Object.FindAnyObjectByType<CoopSession>(),new object[]{true});
                phase++;start=Time.timeAsDouble;return;
            }
            if(Time.timeAsDouble-start>12)throw new Exception("Timeout "+phase);
            if(phase==1){
                var obj=NetworkManager.Singleton.LocalClient?.PlayerObject;
                if(!obj)return;
                player=obj.GetComponent<FirstPersonPlayer>();
                if(!player.IsReadyForInteraction)return;
                root=GameObject.Find("Hedgegrin").transform;
                home=root.position;toward=root.forward;
                Debug.Log("AMBUSH home "+home+" spawn "+player.transform.position+" forward "+toward);
                player.SetMenu(true);
                Move(4.6f);
                start=Time.timeAsDouble;phase++;return;
            }
            if(phase==6){
                if(!NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.ShutdownInProgress) Finish(0);
                return;
            }
            if(phase==5){
                if(!player.IsReadyForInteraction)return;
                var fresh=GameObject.Find("Hedgegrin").transform;
                if(fresh==root||fresh.GetChild(0).localPosition.y > -1.6f||!fresh.Find("Disguise").gameObject.activeSelf)throw new Exception("Reset");
                Debug.Log("AMBUSH PASS reset");phase++;NetworkManager.Singleton.Shutdown();return;
            }
            var body=root.GetChild(0);
            if(phase==2 && Time.timeAsDouble-start>.75){
                if(body.localPosition.y > -1.6f||root.position!=home||!root.Find("Disguise").gameObject.activeSelf)throw new Exception("Inactive");
                Shot("Hidden",.56f);Move(3.55f);phase++;return;
            }
            if(phase==3 && body.gameObject.activeSelf && body.localPosition.y>.67f){
                Shot("Leap",1.55f);Move(6);phase++;return;
            }
            if(phase==4 && Vector3.Distance(root.position,home)>3.1f){
                if(!body.gameObject.activeSelf||root.Find("Disguise").gameObject.activeSelf||Vector3.Distance(root.position,player.transform.position)>3.4f)throw new Exception("Chase");
                Shot("Chase",1.07f);
                phase++;ambush.GetComponent<RunSession>().StartNewRun();start=Time.timeAsDouble;
            }
        }catch(Exception ex){Debug.LogException(ex);Finish(1);}
    }
    static void Move(float distance){
        var cc=player.GetComponent<CharacterController>();
        cc.enabled=false;
        var p=home+toward*distance;
        var terrain=ambush.World.LayoutData.Terrain;
        p.y=terrain.SampleHeight(p)+terrain.transform.position.y+.04f;
        player.transform.SetPositionAndRotation(p,Quaternion.LookRotation(-toward));
        cc.enabled=true;
    }
    static void Shot(string label,float aim){
        Debug.Log("AMBUSH "+label+" monster "+root.position+" player "+player.transform.position+" lift "+root.GetChild(0).localPosition.y);
        var cam=player.PlayerCamera;
        cam.fieldOfView=label=="Hidden"?31:label=="Leap"?45:47;
        cam.transform.LookAt(root.position+Vector3.up*aim);
        var rt=new RenderTexture(1600,1000,24);
        cam.targetTexture=rt;
        var tex=new Texture2D(1600,1000,TextureFormat.RGB24,false);
        ambush.World.Dressing.Renderer.Draw(cam,false);
        cam.Render();
        RenderTexture.active=rt;
        tex.ReadPixels(new Rect(0,0,1600,1000),0,0);tex.Apply();
        Directory.CreateDirectory("Screenshots/Hedgegrin");
        File.WriteAllBytes("Screenshots/Hedgegrin/"+label+".png",tex.EncodeToPNG());
        cam.fieldOfView=75;cam.targetTexture=null;RenderTexture.active=null;rt.Release();Object.Destroy(rt);Object.Destroy(tex);
    }
}
