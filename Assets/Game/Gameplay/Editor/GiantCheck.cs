using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using DeliveryGame.World;
using DeliveryGame.Gameplay;
using DeliveryGame.Gameplay.Editor;
using Object=UnityEngine.Object;
public static class GiantCheck {
 const string D="Assets/Game/Art/Monsters/Bellringer/";
 public static void Build(){
 var shader=AssetDatabase.LoadAssetAtPath<Shader>(D+"Saliva.shader");
 foreach(var msg in ShaderUtil.GetShaderMessages(shader))Debug.Log("Saliva compiler "+msg.message);
 if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("saliva shader");
 var saliva=AssetDatabase.LoadAssetAtPath<Material>(D+"M_Saliva.mat");
 if(!saliva)AssetDatabase.CreateAsset(new Material(shader),D+"M_Saliva.mat");
 var model=AssetDatabase.LoadAssetAtPath<GameObject>(D+"Bellringer.fbx").GetComponentInChildren<SkinnedMeshRenderer>();
 Debug.Log("Materials: "+string.Join(",",model.sharedMaterials.Select(m=>m.name)));
 using(var edit=new PrefabUtility.EditPrefabContentsScope(D+"PF_Bellringer.prefab")){
 var root=edit.prefabContentsRoot;
 foreach(var light in root.GetComponentsInChildren<Light>(true))if(light.name=="Bell light")Object.DestroyImmediate(light.gameObject);
 var skin=root.GetComponentInChildren<SkinnedMeshRenderer>();
 skin.sharedMaterials=model.sharedMaterials.Select(m=>AssetDatabase.LoadAssetAtPath<Material>(D+"M_"+m.name+".mat")).ToArray();
 if(skin.sharedMaterials.Length!=3||skin.sharedMaterials.Any(m=>!m))throw new Exception("missing material");
 }
 AssetDatabase.SaveAssets();
 var scene=EditorSceneManager.OpenScene(GameplayTestSetup.ScenePath);
 var gen=GameObject.Find("RainforestGenerator").GetComponent<RainforestMapGenerator>();
 var patrol=gen.GetComponent<BellringerPatrol>();
 var layout=gen.Generate(1);
 var giant=gen.transform.Find("Rainforest_Generated/Bellringer");
 if(giant.GetComponentsInChildren<Light>(true).Length!=0)throw new Exception("giant light");
 Debug.Log("No giant lights");
 var cam=GameObject.Find("LobbyCamera").GetComponent<Camera>();
 cam.scene=scene;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=RenderSettings.fogColor;cam.fieldOfView=57;
 ShaderUtil.allowAsyncCompilation=false;

 int w=1440,h=960,k=0;
 var rt=new RenderTexture(w,h,24);cam.targetTexture=rt;
 var small=new RenderTexture(300,200,0);
 var sheet=new Texture2D(1200,1200,TextureFormat.RGB24,false);
 var tex=new Texture2D(w,h,TextureFormat.RGB24,false);
 var sample=typeof(BellringerPatrol).GetMethod("PoseAt",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
 void Shot(float t,float x,float y,float z,float aim,float depth,float fov){
 sample.Invoke(patrol,new object[]{(double)t});
 Vector3 eye=giant.TransformPoint(x,y,z);
 if(y==1.02f)eye.y=gen.LayoutData.Terrain.SampleHeight(eye)+1.02f;
 cam.transform.position=eye;cam.transform.LookAt(giant.TransformPoint(0,aim,depth));cam.fieldOfView=fov;
 for(int pass=0;pass<2;pass++){gen.Dressing.Renderer.Draw(cam,false);cam.Render();}
 RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,w,h),0,0);tex.Apply();
 System.IO.File.WriteAllBytes("Logs/Saliva"+k+".png",tex.EncodeToPNG());
 Graphics.Blit(rt,small);RenderTexture.active=small;sheet.ReadPixels(new Rect(0,0,300,200),300*(k%4),200*(5-k/4));k++;
 }
 Shot(43,4,1.02f,21,9,3,60);
 Shot(1.6f,16,5,7,10,3,70);
 Shot(.7f,5,12,17,13.5f,8,40);
 Shot(1.6f,10,22,-7,15,1,52);
 Shot(3,-16,11,1,10,2,69);
 Shot(.7f,9,29,15,11,3,54);
 Shot(3,5,5,-19,10,2,56);
 Shot(224,-6,1.02f,15,11,6,68);
 Shot(43,5,2.3f,21,9.5f,3,57);
 Shot(1,1.3f,8,17,11,8.5f,22);
 sheet.Apply();System.IO.File.WriteAllBytes("Logs/SalivaSheet.png",sheet.EncodeToPNG());
 RenderTexture.active=null;cam.targetTexture=null;rt.Release();small.Release();gen.Clear();
 }
}
