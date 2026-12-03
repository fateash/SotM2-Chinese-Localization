using System.Text.Json;
using System.Text.RegularExpressions;
using SotM2Chinese;

// Offline only: linked production display rules; no game, TMP, font or model calls.
if(args.Length!=5)throw new ArgumentException("catalog probe snapshot contracts output");
var catalog=Catalog.Read(args[0]);
var probe=SurfaceProbeRules.Read(args[1]);
var completion=new RenderedDisplayRules(catalog,probe.DeckNames,probe.Templates);
using var snapshot=JsonDocument.Parse(File.ReadAllText(args[2]));
using var contracts=JsonDocument.Parse(File.ReadAllText(args[3]));
var conditionalCatalogs=new Dictionary<string,DisplayRules>(StringComparer.Ordinal);
if(contracts.RootElement.TryGetProperty("conditionalCatalogs",out var conditional))
 foreach(var entry in conditional.EnumerateArray())
  conditionalCatalogs.Add(entry.GetProperty("id").GetString()!,new DisplayRules(entry.GetProperty("displayEntries").Deserialize<DisplayEntry[]>()!));
string Str(JsonElement x,string k)=>x.GetProperty(k).GetString()!;
string? Dynamic(JsonElement x,string source)=>x.GetProperty("inCardView").GetBoolean()
 ? probe.ApplyCardTitle(Str(x,"objectName"),source,x.TryGetProperty("deckNameTitle",out var nt) && nt.GetBoolean()) ?? probe.Dynamic!.ApplyCardButton(Str(x,"path"),Str(x,"cardId"),source)
 : probe.Apply(Str(x,"path"),source);
string? BaseMatch(JsonElement x,string source)=>x.TryGetProperty("catalogId",out var cid)
 ? conditionalCatalogs[cid.GetString()!].Apply(Str(x,"objectName"),Str(x,"cardId"),source)
 : (x.GetProperty("inCardView").GetBoolean()
    ? probe.ApplyCardTitle(Str(x,"objectName"),source,x.TryGetProperty("deckNameTitle",out var nt) && nt.GetBoolean())
    : probe.ApplyDeckName(Str(x,"path"),source))
   ?? catalog.UiText(Str(x,"objectName"),source) ?? catalog.DisplayRules.Apply(Str(x,"objectName"),Str(x,"cardId"),source) ?? Dynamic(x,source);
string? Match(JsonElement x,string source){
 var previous=probe.ApplyEnvironmentDeckTitle(Str(x,"objectName"),source,x.TryGetProperty("environmentDeckTitle",out var env) && env.GetBoolean())??BaseMatch(x,source);
 if(x.TryGetProperty("catalogId",out _))return previous;
 return completion.Apply(Str(x,"path"),Str(x,"objectName"),Str(x,"cardId"),x.GetProperty("inCardView").GetBoolean(),(x.TryGetProperty("cardButtonCandidate",out var b) && b.GetBoolean()) || (x.TryGetProperty("buttonLabel",out var bl) && bl.GetBoolean()),source,previous,x.TryGetProperty("effectTooltip",out var et) && et.GetBoolean(),x.TryGetProperty("buttonLabel",out var label) && label.GetBoolean(),x.TryGetProperty("nemesisTooltip",out var nemesis) && nemesis.GetBoolean(),x.TryGetProperty("boundFullBody",out var full) && full.GetBoolean())??previous;
}
var contexts=contracts.RootElement.GetProperty("families").EnumerateArray()
 .SelectMany(f=>f.GetProperty("contexts").EnumerateArray())
 .Where(c=>c.TryGetProperty("case",out _)).Select(c=>c.GetProperty("case")).ToArray();
foreach(var c in contexts){
 bool dynamicOnly=c.TryGetProperty("matchLayer",out var layer) && layer.GetString()=="dynamic";
 bool logoOnly=c.TryGetProperty("matchLayer",out var logoLayer) && logoLayer.GetString()=="villain-logo";
 bool deckOnly=c.TryGetProperty("matchLayer",out var deckLayer) && deckLayer.GetString()=="villain-deckback";
 var deckMatch=deckOnly && VillainDeckBackRules.CanReplace(Str(c,"expectedSprite"),Str(c,"source"),c.GetProperty("boundMain").GetBoolean(),c.GetProperty("deckBack").GetBoolean(),c.GetProperty("fullCard").GetBoolean(),c.GetProperty("width").GetSingle(),c.GetProperty("height").GetSingle());
 bool heroOnly=c.TryGetProperty("matchLayer",out var heroLayer) && heroLayer.GetString()=="hero-art";
 var heroMatch=heroOnly?HeroArtRules.Resolve(Str(c,"expectedSprite"),Str(c,"source"),c.GetProperty("logo").GetBoolean(),c.GetProperty("bound").GetBoolean(),c.GetProperty("deckBack").GetBoolean(),c.GetProperty("fullCard").GetBoolean(),c.GetProperty("width").GetSingle(),c.GetProperty("height").GetSingle()):null;
 var actual=heroOnly?heroMatch:deckOnly?(deckMatch?"SotM2ZH."+Str(c,"source"):null):logoOnly?(VillainLogoRules.CanReplace(Str(c,"expectedSprite"),Str(c,"source"),c.GetProperty("boundLogo").GetBoolean())?"SotM2ZH."+Str(c,"source"):null)
  :dynamicOnly?Dynamic(c,Str(c,"source")):Match(c,Str(c,"source"));
 if(dynamicOnly && Match(c,Str(c,"source"))!=Str(c,"integratedExpected"))
  throw new InvalidDataException("Integrated catalog contract failed: "+Str(c,"path")+" / "+Str(c,"source"));
 var expected=c.GetProperty("expected").ValueKind==JsonValueKind.Null?null:Str(c,"expected");
 if(actual!=expected)throw new InvalidDataException("Coverage contract failed: "+Str(c,"path")+" / "+Str(c,"source")+"\nEXPECTED: "+expected+"\nACTUAL: "+actual);
 if(c.TryGetProperty("expectedInlineFonts",out var fonts) && !RenderedDisplayRules.RequiredInlineFonts(actual??Str(c,"source")).SequenceEqual(fonts.EnumerateArray().Select(x=>x.GetString()!)))
  throw new InvalidDataException("Inline font contract failed: "+Str(c,"source"));
 if(c.TryGetProperty("titleRole",out var role) && SurfaceProbeRules.IsEnvironmentTitleRole(Str(c,"objectName"),Str(role,"parent"),role.GetProperty("isDeckBack").GetBoolean(),role.GetProperty("isBoundTitle").GetBoolean())!=role.GetProperty("expected").GetBoolean())
  throw new InvalidDataException("Environment title role contract failed: "+Str(c,"path"));
 if(c.TryGetProperty("expectedRatingInset",out var ratingInset) && RenderedDisplayRules.IsInsetNewGameRating(Str(c,"path"),Str(c,"objectName"),actual??Str(c,"source"))!=ratingInset.GetBoolean())
  throw new InvalidDataException("Rating layout contract failed: "+Str(c,"path"));
 if(c.TryGetProperty("expectedSectionInset",out var inset) && RenderedDisplayRules.IsInsetNewGameSection(Str(c,"path"),Str(c,"objectName"),actual??Str(c,"source"))!=inset.GetBoolean())
  throw new InvalidDataException("Section layout contract failed: "+Str(c,"path"));
}
// Recognize a translated mixed-language observation only when a complete source
// at the same control produces exactly that output. A Chinese suffix alone is insufficient.
var provenOutputs=new HashSet<(string Path,string Card,string Name,bool InCard,string Text)>();
var currentSourceOutputs=new Dictionary<(string Path,string Card,string Name,bool InCard,string Text),List<object>>();
foreach(var x in snapshot.RootElement.GetProperty("samples").EnumerateArray()){
 if(x.GetProperty("truncated").GetBoolean() || (Str(x,"inputSource")!="TextString" && Str(x,"inputSource")!="TextInputBox" && Str(x,"inputSource")!="StringBuilderArgument"))continue;
 // Preserve proof of pre-completion output in historical sessions; origin is not full localization.
 var current=Match(x,Str(x,"source"));
 foreach(var output in new[]{current,BaseMatch(x,Str(x,"source"))})
  if(output!=null && output!=Str(x,"source")){
   var key=(Str(x,"path"),Str(x,"cardId"),Str(x,"objectName"),x.GetProperty("inCardView").GetBoolean(),output);
   provenOutputs.Add(key);
   if(current!=null && current!=output){
    if(!currentSourceOutputs.ContainsKey(key))currentSourceOutputs[key]=new();
    currentSourceOutputs[key].Add(new{sourceId=Str(x,"id"),target=current});
   }
  }
}
object Classify(JsonElement x){
 string source=Str(x,"source"),reason="unresolved-full-string";string? target=null;
 bool elsewhere=false;
 if(x.GetProperty("truncated").GetBoolean())reason="truncated-evidence";
 else if(Str(x,"inputSource")!="TextString" && Str(x,"inputSource")!="TextInputBox" && Str(x,"inputSource")!="StringBuilderArgument")reason="protected-input-buffer";
 else if(Regex.IsMatch(source,@"\A\s*[+-]?\d+(?:\.\d+)?\s*\z"))reason="protected-number";
 else if(Regex.IsMatch(source,@"\A<size=75%>[+-]</size><space=-0\.1em>[0-9]{1,6}\z"))reason="protected-number-markup";
 else {
  target=Match(x,source);
  if(target!=null && target!=source)reason="current-rule-match";
  else {
   string visible=Regex.Replace(source,@"<[^<>]*>","");
   if(DisplayScope.ContainsHan(visible) && !Regex.IsMatch(visible,"[A-Za-z]"))reason="localized-text-observed";
   else if(provenOutputs.Contains((Str(x,"path"),Str(x,"cardId"),Str(x,"objectName"),x.GetProperty("inCardView").GetBoolean(),source)))reason="translated-output-observed";
   else {
    elsewhere=catalog.Ui.Any(e=>e.Source==source) || catalog.Display.Any(e=>e.Mode=="exact" && e.Source==source)
     || contexts.Where(c=>!c.TryGetProperty("catalogId",out _)).Any(c=>Match(c,source)!=null);
    if(elsewhere)reason="known-source-route-gap";
   }
  }
 }
 currentSourceOutputs.TryGetValue((Str(x,"path"),Str(x,"cardId"),Str(x,"objectName"),x.GetProperty("inCardView").GetBoolean(),source),out var originOutputs);
 return new {id=Str(x,"id"),reason,target,knownTranslationElsewhere=elsewhere,sourceReplayOutputs=originOutputs??new(),
  capturedDynamicMatch=x.GetProperty("markerCandidate").GetBoolean(),liveAccepted=false};
}
var rows=snapshot.RootElement.GetProperty("samples").EnumerateArray().Select(Classify).ToList();
foreach(var c in contracts.RootElement.GetProperty("classificationCases").EnumerateArray()){
 var classified=JsonSerializer.SerializeToElement(Classify(c));
 if(Str(classified,"reason")!=Str(c,"expectedReason"))throw new InvalidDataException("Classification contract failed: "+Str(c,"id"));
}
File.WriteAllText(args[4],JsonSerializer.Serialize(new{schemaVersion=1,contractChecks=contexts.Length,rows},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine("COVERAGE_REPLAY_COMPLETE "+rows.Count+" samples; "+contexts.Length+" context contracts");
