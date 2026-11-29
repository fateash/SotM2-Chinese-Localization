using System.IO.Compression;
using Handelabra.Sentinels2.View;
using UnityEngine;
using UnityEngine.UI;
using UObj=UnityEngine.Object;

namespace SotM2Chinese;
// Uses the existing CardView image hooks. Never changes a model or layout property.
internal static class HeroArtwork {
 sealed class Binding {
  internal CardView View=null!;
  internal string Expected="",Key="";
  internal Image? Image;
  internal Sprite? Original,Replacement;
 }
 sealed class Artwork {
  internal Texture2D Texture=null!;
  internal readonly Dictionary<int,(Sprite Original,Sprite Replacement)> Sprites=new();
 }
 static readonly Dictionary<int,Binding> views=new();
 static readonly Dictionary<string,Artwork> assets=new(StringComparer.Ordinal);
 static readonly HashSet<string> failed=new(StringComparer.Ordinal);
 static bool inSetter;
 static readonly HashSet<string> reports=new(StringComparer.Ordinal);
 [System.Diagnostics.Conditional("SOTM_DIAGNOSTICS")]
 internal static void Report(string key,string message){
  if(reports.Count<256 && reports.Add(key))Plugin.Instance.Log.LogMessage(message);
 }
 internal static void ExpectImage(CardView view,Image image,string name){
  if(view==null || image==null || view.MainImage!=image)return;
  Expect(view,name);
 }
 static void Expect(CardView view,string name){
  if(!Plugin.Chinese || view==null)return;
  var id=view.GetInstanceID();
  if(!views.TryGetValue(id,out var state)) {
   if(!HeroArtRules.Known(name,false))return;
   views[id]=state=new Binding{View=view};
  }
  if(state.View!=view || state.Expected!=name){Restore(state);state.View=view;state.Expected=name??"";}
 }
 static void Restore(Binding state){
  if(state.Image!=null && state.Replacement!=null && state.Image.sprite==state.Replacement){
   inSetter=true;try{state.Image.sprite=state.Original;}finally{inSetter=false;}
  }
  state.Image=null;state.Original=null;state.Replacement=null;state.Key="";
 }
 static Sprite? Replacement(string key,Sprite original){
  if(failed.Contains(key))return null;
  Texture2D? pending=null;
  try {
   var size=HeroArtRules.Sizes[key];
   if(!assets.TryGetValue(key,out var art)){
    // Open only the requested entry. Release CPU pixel storage after GPU upload.
    using var zip=ZipFile.OpenRead(Path.Combine(Plugin.Root,"hero-art.zip"));
    var rgba=zip.GetEntry(key+".rgba");var rgb=zip.GetEntry(key+".rgb");var bc1=zip.GetEntry(key+".bc1");
    int count=(rgba!=null?1:0)+(rgb!=null?1:0)+(bc1!=null?1:0);
    if(count!=1)throw new InvalidDataException("Missing or ambiguous artwork format: "+key);
    if(bc1!=null && !key.StartsWith("deckback/",StringComparison.Ordinal))throw new InvalidDataException("BC1 restricted to full deckbacks: "+key);
    int textureWidth=bc1!=null?(size.Width+3)/4*4:size.Width;
    int textureHeight=bc1!=null?(size.Height+3)/4*4:size.Height;
    var format=bc1!=null?TextureFormat.DXT1:rgb!=null?TextureFormat.RGB24:TextureFormat.RGBA32;
    if(bc1!=null && !SystemInfo.SupportsTextureFormat(format))throw new NotSupportedException("DXT1 unsupported; original retained");
    var entry=bc1??rgb??rgba!;
    int length=bc1!=null?checked(textureWidth*textureHeight/2):checked(size.Width*size.Height*(rgb!=null?3:4));
    if(entry.Length!=length)throw new InvalidDataException("Unexpected artwork size: "+key);
    var bytes=new byte[length];
    using(var stream=entry.Open()){
     int read=0;while(read<length){int n=stream.Read(bytes,read,length-read);if(n==0)throw new EndOfStreamException();read+=n;}
     if(stream.ReadByte()!=-1)throw new InvalidDataException("Trailing artwork bytes");
    }
    pending=new Texture2D(textureWidth,textureHeight,format,false);
    pending.name="SotM2ZH.Texture."+key;pending.filterMode=FilterMode.Bilinear;pending.wrapMode=TextureWrapMode.Clamp;
    pending.LoadRawTextureData(bytes);pending.Apply(false,true);
    pending.hideFlags|=HideFlags.DontUnloadUnusedAsset;UObj.DontDestroyOnLoad(pending);
    art=new Artwork{Texture=pending};assets.Add(key,art);pending=null;
   }
   int id=original.GetInstanceID();
   if(art.Sprites.TryGetValue(id,out var cached) && cached.Original==original && cached.Replacement!=null)return cached.Replacement;
   var pivot=new Vector2(original.pivot.x/original.rect.width,original.pivot.y/original.rect.height);
   var sprite=Sprite.Create(art.Texture,new Rect(0,0,size.Width,size.Height),pivot,original.pixelsPerUnit,0,SpriteMeshType.FullRect,original.border);
   if(sprite==null)throw new InvalidDataException("Sprite creation failed");
   sprite.name="SotM2ZH."+key;sprite.hideFlags|=HideFlags.DontUnloadUnusedAsset;UObj.DontDestroyOnLoad(sprite);
   art.Sprites[id]=(original,sprite);return sprite;
  }catch(Exception e){
   if(pending!=null)UObj.Destroy(pending);
   failed.Add(key);Report("hero-art-fallback|"+key,"HERO_ART_FALLBACK key="+key+" original retained: "+e);return null;
  }
 }
 internal static void BeforeSprite(Image image,ref Sprite value){
  if(!Plugin.Chinese || inSetter || image==null || value==null)return;
  if(!HeroArtRules.Known(value.name,false))return;
  var view=image.GetComponentInParent<CardView>();
  Report("seen|"+value.name+"|"+value.rect.width+"x"+value.rect.height+"|"+(view!=null),
   "HERO_ART_SEEN sprite="+value.name+" size="+value.rect.width+"x"+value.rect.height+" cardView="+(view!=null)+" boundLogo="+(view!=null && view.LogoImage==image)+" boundMain="+(view!=null && view.MainImage==image));
  if(view==null)return;
  if(view.MainImage!=image)return;
  if(!views.TryGetValue(view.GetInstanceID(),out var state) || state.View!=view)return;
  var key=HeroArtRules.Resolve(state.Expected,value.name,false,true,view.IsDeckBack,view.IsFullCard,value.rect.width,value.rect.height);
  if(key==null){
   Report("rejected|"+state.Expected+"|"+value.name+"|"+value.rect.width+"x"+value.rect.height,
    "HERO_ART_REJECTED expected="+state.Expected+" actual="+value.name+" size="+value.rect.width+"x"+value.rect.height+" boundMain=True");
   return;
  }
  var replacement=Replacement(key,value);if(replacement==null)return;
  if(state.Image!=null && state.Image!=image)Restore(state);
  state.Image=image;state.Original=value;state.Replacement=replacement;state.Key=key;value=replacement;
  Report("hero-art|"+key,"HERO_ART_APPLIED key="+key+" bound=CardView."+"MainImage");
 }
 internal static void Refresh(){
  if(!Plugin.Chinese)return;
  foreach(var pair in views.ToArray()){
   var state=pair.Value;var view=state.View;
   if(view==null){views.Remove(pair.Key);continue;}
   if(!view.gameObject.activeInHierarchy || !view.gameObject.scene.IsValid())continue;
   var image=view.MainImage;
   if(state.Image!=null && state.Image!=image)Restore(state);
   if(image==null)continue;
   if(image.sprite==state.Replacement && state.Original!=null){
    var original=state.Original;
    var key=HeroArtRules.Resolve(state.Expected,original.name,false,true,view.IsDeckBack,view.IsFullCard,original.rect.width,original.rect.height);
    if(key==state.Key)continue;
    Restore(state);
   }
   var current=image.sprite;if(current==null)continue;
   var replacement=current;BeforeSprite(image,ref replacement);
   if(replacement==current)continue;
   inSetter=true;try{image.sprite=replacement;}finally{inSetter=false;}
  }
 }
}
