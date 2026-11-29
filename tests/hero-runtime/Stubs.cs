// Offline lifecycle model only; these stubs are never part of the plugin.
namespace UnityEngine {
 public class Object {static int next;readonly int id=++next;public int GetInstanceID()=>id;public static void DontDestroyOnLoad(Object o){} public static void Destroy(Object o){} public HideFlags hideFlags;public string name="";}
 [Flags]public enum HideFlags{DontUnloadUnusedAsset=1} public enum FilterMode{Bilinear} public enum TextureWrapMode{Clamp}public enum TextureFormat{RGBA32,RGB24,DXT1}public enum SpriteMeshType{FullRect}
 public struct Vector2{public float x,y;public Vector2(float x,float y){this.x=x;this.y=y;}}
 public struct Vector4{public float x,y,z,w;}
 public struct Rect{public float width,height;public Rect(float x,float y,float w,float h){width=w;height=h;}}
 public static class SystemInfo{public static bool Dxt1Supported=true;public static bool SupportsTextureFormat(TextureFormat f)=>f!=TextureFormat.DXT1||Dxt1Supported;}
 public class Texture2D:Object{public static int Created;public int Width,Height;public TextureFormat Format;public FilterMode filterMode;public TextureWrapMode wrapMode;public Texture2D(int w,int h,TextureFormat f,bool mip){Width=w;Height=h;Format=f;Created++;}public void LoadRawTextureData(byte[] b){if(b.Length!=(Format==TextureFormat.DXT1?Width*Height/2:Width*Height*(Format==TextureFormat.RGB24?3:4)))throw new Exception("Pixel length");} public void Apply(bool mip,bool unreadable){}}
 public class Sprite:Object{public Texture2D? Texture;public Rect rect;public Vector2 pivot;public float pixelsPerUnit=100;public Vector4 border; public static Sprite Create(Texture2D t,Rect r,Vector2 p,float ppu,uint e,SpriteMeshType m,Vector4 b)=>new(){Texture=t,rect=r,pivot=new Vector2(p.x*r.width,p.y*r.height),pixelsPerUnit=ppu,border=b};}
 public struct Scene{public bool IsValid()=>true;}public class GameObject{public bool activeInHierarchy=true;public Scene scene=new();}
}
namespace UnityEngine.UI{public class Image:UnityEngine.Object{public UnityEngine.Sprite? sprite;public Handelabra.Sentinels2.View.CardView? View;public T? GetComponentInParent<T>()where T:class=>View as T;}}
namespace Handelabra.Sentinels2.View{public class CardView:UnityEngine.Object{public UnityEngine.GameObject gameObject=new();public UnityEngine.UI.Image? LogoImage,MainImage;public bool IsDeckBack,IsFullCard;}}
namespace SotM2Chinese{internal sealed class Logger{public void LogMessage(string m)=>Plugin.Messages.Add(m);}internal sealed class Host{internal Logger Log=new();}internal static class Plugin{internal static Host Instance=new();internal static bool Chinese=true;internal static string Root="";internal static List<string> Messages=new();internal static void Once(string k,string m)=>Messages.Add(m);}}
