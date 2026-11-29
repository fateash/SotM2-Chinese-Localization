using SotM2Chinese;
using UnityEngine;
using UnityEngine.UI;
using Handelabra.Sentinels2.View;
using System.IO.Compression;
int checks=0;
void Check(bool b,string why){checks++;if(!b)throw new Exception(why);}
Sprite Original(string name,int w,int h,float ppu=100)=>new(){name=name,rect=new Rect(0,0,w,h),pivot=new Vector2(w*.25f,h*.75f),pixelsPerUnit=ppu,border=new Vector4{x=2,y=3,z=4,w=5}};
void Set(Image image,Sprite original){var s=original;HeroArtwork.BeforeSprite(image,ref s);image.sprite=s;}
string temp=Path.Combine(Path.GetTempPath(),"hero-test-"+Guid.NewGuid());Directory.CreateDirectory(temp);Plugin.Root=temp;
try{
 using(var zip=ZipFile.Open(Path.Combine(temp,"hero-art.zip"),ZipArchiveMode.Create)){
  foreach(var key in new[]{"front/LegacyCharacter","thumbnail/LegacyDeckBack","deckback/LegacyDeckBack","front/TachyonCharacter"}){
   var size=HeroArtRules.Sizes[key];bool bc1=key.StartsWith("deckback/"),rgb=key.StartsWith("front/");
   int length=bc1?((size.Width+3)/4*4)*((size.Height+3)/4*4)/2:size.Width*size.Height*(rgb?3:4);
   using var s=zip.CreateEntry(key+(bc1?".bc1":rgb?".rgb":".rgba")).Open();s.Write(new byte[key=="front/TachyonCharacter"?4:length]);
  }
  var sz=HeroArtRules.Sizes["deckback/TempestDeckBack"];
  using(var block=zip.CreateEntry("deckback/TempestDeckBack.bc1").Open())block.Write(new byte[((sz.Width+3)/4*4)*((sz.Height+3)/4*4)/2]);
  foreach(var name in new[]{"thumbnail/BunkerDeckBack.rgb","thumbnail/BunkerDeckBack.rgba","thumbnail/HakaDeckBack.rgb","deckback/TachyonDeckBack.bc1","front/RaCharacter.bc1"}){
   using var stream=zip.CreateEntry(name).Open();stream.Write(new byte[4]);
  }
 }
 Check(HeroArtRules.Sizes.Count==36 && !HeroArtRules.Sizes.Keys.Any(k=>k.StartsWith("logo/")),"only 36 composites ship");
 foreach(var row in HeroArtRules.Sizes.Where(e=>e.Key.StartsWith("front/"))){
  string name=row.Key[6..];var size=row.Value;
  foreach(bool fullLayout in new[]{true,false})foreach(string actual in new[]{name,name+"(Clone)"})
   Check(HeroArtRules.Resolve(name,actual,false,true,false,fullLayout,size.Width,size.Height)==row.Key,"native static front in bound MainImage with engine suffix");
  foreach(var invalid in new[]{name+"(Clone)(Clone)",name+" Variant",name+" (Clone)",name.ToLowerInvariant(),"FirstAppearance"+name,name+"Back",name+"Animator",name+"Logo"})
   Check(HeroArtRules.Resolve(name,invalid,false,true,false,true,size.Width,size.Height)==null,"unapproved identity excluded: "+invalid);
  Check(HeroArtRules.Resolve(name,name,true,true,false,true,size.Width,size.Height)==null,"LogoImage excluded");
  Check(HeroArtRules.Resolve(name,name,false,false,false,true,size.Width,size.Height)==null,"bound MainImage required");
  Check(HeroArtRules.Resolve(name,name,false,true,true,true,size.Width,size.Height)==null,"deckback role excluded");
  Check(HeroArtRules.Resolve(name,name,false,true,false,true,600,1015)==null,"wrong size excluded");
 }
 var view=new CardView();var main=new Image{View=view};var logo=new Image{View=view};view.MainImage=main;view.LogoImage=logo;
 var english=Original("LegacyCharacter(Clone)",1200,2030);
 HeroArtwork.ExpectImage(view,main,"LegacyCharacter");Set(main,english);
 Check(main.sprite!.name=="SotM2ZH.front/LegacyCharacter","actual loading boundary + static front clone");var zh=main.sprite!;
 Check(zh.pivot.x==300&&zh.pivot.y==1522.5f&&zh.pixelsPerUnit==100&&zh.border.w==5,"original sprite geometry preserved");
 Check(zh.Texture!.Format==TextureFormat.RGB24,"opaque front uses RGB24");
 int textures=Texture2D.Created;HeroArtwork.Refresh();Check(main.sprite==zh&&Texture2D.Created==textures,"refresh idempotent");
 HeroArtwork.ExpectImage(view,logo,"LegacyCharacter");Set(logo,english);Check(logo.sprite==english,"wrong bound image ignored");
 var standalone=Original("LegacyLogo",1000,512);HeroArtwork.ExpectImage(view,logo,standalone.name);Set(logo,standalone);Check(logo.sprite==standalone,"standalone hero logo does not load");
 HeroArtwork.ExpectImage(view,main,"FirstAppearanceLegacyCharacter");Check(main.sprite==english,"variant switch restores original");
 Set(main,english);Check(main.sprite==english,"stale async front rejected after owner switch");
 HeroArtwork.ExpectImage(view,main,"LegacyCharacterBack");var incapacitated=Original("LegacyCharacterBack",1200,2030);Set(main,incapacitated);Check(main.sprite==incapacitated,"incapacitated art excluded");
 HeroArtwork.ExpectImage(view,main,"LegacyCharacter");Set(main,english);Check(main.sprite==zh,"cached sprite reused");
 var wrong=Original("LegacyCharacter",1200,2029);Set(main,wrong);Check(main.sprite==wrong,"wrong dimensions retained");
 HeroArtwork.ExpectImage(view,main,"TachyonCharacter");var tachyon=Original("TachyonCharacter",1200,2030);Set(main,tachyon);Check(main.sprite==tachyon,"corrupt front retains original");
 HeroArtwork.ExpectImage(view,main,"BunkerCharacter");var bunker=Original("BunkerCharacter",1200,2030);Set(main,bunker);Check(main.sprite==bunker,"missing front retains original");
 view.IsDeckBack=true;view.IsFullCard=false;
 var small=Original("LegacyDeckBack",600,600);HeroArtwork.ExpectImage(view,main,small.name);Set(main,small);
 Check(main.sprite!.name=="SotM2ZH.thumbnail/LegacyDeckBack","accepted thumbnail retained");
 Check(main.sprite!.Texture!.Format==TextureFormat.RGBA32,"legacy RGBA compatibility retained");
 view.IsFullCard=true;HeroArtwork.Refresh();Check(main.sprite==small,"same-name size-role switch restores");
 var full=Original("LegacyDeckBack",1505,2048);Set(main,full);Check(main.sprite!.name=="SotM2ZH.deckback/LegacyDeckBack","full deckback retained");
 Check(main.sprite!.Texture!.Format==TextureFormat.DXT1,"full deckback loads native BC1");
 Check(main.sprite.Texture.Width==1508 && main.sprite.Texture.Height==2048 && main.sprite.rect.width==1505 && main.sprite.rect.height==2048,"block padding does not change visible dimensions");
 Check(Texture2D.Created==3,"only three requested valid textures loaded");
 view.IsDeckBack=false;HeroArtwork.Refresh();Check(main.sprite==full,"leaving deckback role restores");
 HeroArtwork.ExpectImage(view,main,"LegacyCharacter");Set(main,english);Check(main.sprite==zh,"front-back-front pool cycle");
 var next=new Image{View=view};view.MainImage=next;HeroArtwork.ExpectImage(view,next,"LegacyCharacter");Set(next,english);
 Check(main.sprite==english&&next.sprite==zh,"rebinding restores old component");
 var other=new CardView();var otherMain=new Image{View=other};other.MainImage=otherMain;HeroArtwork.ExpectImage(other,otherMain,"LegacyCharacter");
 var otherOriginal=Original("LegacyCharacter",1200,2030,200);Set(otherMain,otherOriginal);Check(otherMain.sprite!.pixelsPerUnit==200,"per-original geometry shares texture");
 Check(Texture2D.Created==3,"cross-view texture reuse");
 view.IsDeckBack=true;view.IsFullCard=false;
 foreach(var name in new[]{"BunkerDeckBack","HakaDeckBack"}){
  var source=Original(name,600,600);HeroArtwork.ExpectImage(view,next,name);Set(next,source);
  Check(next.sprite==source,"ambiguous/truncated data retains original: "+name);
 }
 Check(HeroArtRules.Resolve("LegacyDeckBack","LegacyDeckBack(Clone)",false,true,true,false,600,600)==null,"deckback name rules unchanged");
 view.IsFullCard=true;
 var badBack=Original("TachyonDeckBack",1505,2048);HeroArtwork.ExpectImage(view,next,badBack.name);Set(next,badBack);
 Check(next.sprite==badBack,"truncated BC1 keeps original");
 view.IsDeckBack=false;var wrongBc=Original("RaCharacter",1200,2030);HeroArtwork.ExpectImage(view,next,wrongBc.name);Set(next,wrongBc);
 Check(next.sprite==wrongBc,"BC1 not allowed on character fronts");
 view.IsDeckBack=true;SystemInfo.Dxt1Supported=false;
 var unsupported=Original("TempestDeckBack",1505,2048);HeroArtwork.ExpectImage(view,next,unsupported.name);Set(next,unsupported);
 Check(next.sprite==unsupported,"unsupported GPU format keeps original");SystemInfo.Dxt1Supported=true;
 Check(Texture2D.Created==3,"bad encodings allocate no textures");
 Plugin.Chinese=false;var untouched=english;HeroArtwork.BeforeSprite(next,ref untouched);Check(untouched==english,"disabled Chinese ignored");
 Check(Plugin.Messages.Count(m=>m.Contains("HERO_ART_FALLBACK"))==7,"bounded fallback diagnostics");
 Console.WriteLine($"HERO_ART_LIFECYCLE_PASS {checks} assertions; offline Unity stubs, not live rendering");
}finally{Directory.Delete(temp,true);}
