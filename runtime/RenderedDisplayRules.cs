using System.Text.RegularExpressions;
namespace SotM2Chinese;
// Completes display-time expansions and alternate power-button rendering. No engine calls.
// Match whole authored rule lines for the bound card, never arbitrary name substrings.
public sealed class RenderedDisplayRules {
 readonly Catalog catalog;
 readonly DynamicDisplayRules? namedDynamic;
 readonly Dictionary<string,(Regex Pattern,string[] Names)[]> parameterNames=new(StringComparer.Ordinal);
 readonly Dictionary<string,HashSet<string>> incapSources=new(StringComparer.Ordinal);
 readonly Dictionary<string,string> names=new(StringComparer.Ordinal);
 readonly Dictionary<string,string> foldedNames=new(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,BodyRule[]> rules=new(StringComparer.Ordinal);
 readonly Dictionary<string,string> grantedHeroPowers=new(StringComparer.Ordinal);
 static readonly Regex Token=new(@"\{[^{}]+\}",RegexOptions.CultureInvariant);
 const string HeroSprite="<sprite name=\"H\" color=#000000>";
 const string HeroSpritePattern="<sprite name=\"H\" color=#(?:000000|FFFFFF)>";
 // Only catalog-authored whole lines inside a bound card body are eligible.
 // Strikethrough is native state decoration; retain it on both languages.
 const string LineStart=@"(?<prefix>(?:\A|\r\n|\n|\r|\\r\\n|\\n|\\r|<style=PowerBody>|<style=ReactionBody>|<b><i>Setup</i></b>: )(?:<s>)?)";
 const string LineEnd=@"(?=\r|\n|\\r|\\n|</style>|</s>|\z)";
 // Each capture belongs to a reviewed complete card line. Never infer a rule or evaluate H/X.
 sealed record BodyRule(Regex Pattern,string Target,int HCount,int AnnotationCount);
 const string Number=@"[+−-]?[0-9]{1,6}";
 const string StarNumber=@"(?:<b>\*"+Number+@"\*</b>|\*"+Number+@"\*)";
 const string NumericPreview=@"(?:\("+Number+@"\)|\(<b>"+Number+@"</b>\)|<b>\("+Number+@"\)</b>)";
 // Native previews can wrap an empty candidate (or a list item) in nobr.
 // Only the known tags are lexed here; balanced structure is checked below.
 const string AnnotationText=@"(?:[^<>\r\n()]|</?nobr>){1,1024}";
 const string Annotation=@"(?:<b>\("+AnnotationText+@"\)</b>|\(<b>"+AnnotationText+@"</b>\)|\("+AnnotationText+@"\))";
 static readonly Regex HExpression=new(HeroSpritePattern+@"(?:(?: (?:minus|plus) |[减加])[12])?",RegexOptions.CultureInvariant);
 static readonly (string En,string Zh)[] Comparisons={
  ("second highest HP","生命值第二高"),("second lowest HP","生命值第二低"),
  ("highest HP","生命值最高"),("lowest HP","生命值最低"),
  ("most Ongoing cards in play","场上持续牌最多"),("most cards in play","场上卡牌最多"),
  ("fewest cards in hand","手牌最少"),("Citizen cards in play","光民牌"),("Citizen cards in the Villain trash","光民牌")
 };
 static string Slot(string kind,int i)=>"\uE000"+kind+i+"\uE001";
 static string HKey(string value)=>value.Contains("minus",StringComparison.Ordinal)||value.Contains('减')?"-"+value[^1]
  :value.Contains("plus",StringComparison.Ordinal)||value.Contains('加')?"+"+value[^1]:"H";
 static BodyRule RenderedRule(string source,string target){
  var fields=new Dictionary<string,string>();var hSlots=new Dictionary<string,Queue<int>>();int hn=0,an=0;
  source=HExpression.Replace(source,m=>{
   int n=hn++;string key=HKey(m.Value);if(!hSlots.ContainsKey(key))hSlots[key]=new();hSlots[key].Enqueue(n);
   string literal=Regex.Escape(m.Value).Replace(Regex.Escape("#000000"),"#(?:000000|FFFFFF)");
   fields[Slot("h",n)]="(?<h"+n+">"+literal+"|"+StarNumber+")";return Slot("h",n);
  });
  target=HExpression.Replace(target,m=>hSlots.TryGetValue(HKey(m.Value),out var q)&&q.Count>0?Slot("h",q.Dequeue()):m.Value);
  // Pair each comparator occurrence with its translated anchor; include all occurrences,
  // e.g. highest and lowest on the same character face. Insertion cannot change the authored numbers.
  var cmp=new Regex(string.Join("|",Comparisons.Select(p=>Regex.Escape(p.En))),RegexOptions.CultureInvariant);
  var insertions=new List<(int At,string Marker)>();var consumed=new Dictionary<string,int>();
  source=cmp.Replace(source,m=>{
   string zh=Comparisons.First(p=>p.En==m.Value).Zh;if(m.Value.StartsWith("Citizen cards",StringComparison.Ordinal) && target.Contains("光民牌数量",StringComparison.Ordinal))zh="光民牌数量";int from=consumed.TryGetValue(zh,out var prior)?prior:0;
   int pos=target.IndexOf(zh,from,StringComparison.Ordinal);if(pos<0)return m.Value;
   consumed[zh]=pos+zh.Length;int n=an++;string marker=Slot("a",n);
   fields[marker]="(?<a"+n+"> "+(m.Value.StartsWith("Citizen cards",StringComparison.Ordinal)?NumericPreview:Annotation)+")?";insertions.Add((pos+zh.Length,marker));return m.Value+marker;
  });
  foreach(var item in insertions.OrderByDescending(x=>x.At))target=target.Insert(item.At,item.Marker);
  int where=source.IndexOf("where X",StringComparison.Ordinal),end=where<0?-1:source.IndexOf('.',where);
  int zhX=target.IndexOf("X为",StringComparison.Ordinal),zhEnd=zhX<0?-1:target.IndexOf('。',zhX);
  if(end>=0 && zhEnd>=0){string marker=Slot("x",0);fields[marker]="(?<live> "+NumericPreview+")?";source=source.Insert(end,marker);target=target.Insert(zhEnd,marker);}
  string pattern=Regex.Escape(source);foreach(var f in fields)pattern=pattern.Replace(Regex.Escape(f.Key),f.Value);
  // A prior display pass may already have localized an inline phase while this line
  // was still unknown. Accept those exact phase tokens without changing rule text.
  foreach(var phase in new[]{("START","开始"),("PLAY","出牌"),("POWER","异能"),("DRAW","抽牌"),("END","结束"),("INCAPACITATED","失能")}){
   string en="<nobr><b>"+phase.Item1+" PHASE</b></nobr>",zh="<nobr><b>"+phase.Item2+"阶段</b></nobr>";
   pattern=pattern.Replace(Regex.Escape(en),"(?:"+Regex.Escape(en)+"|"+Regex.Escape(zh)+")");
  }
  return new(new Regex(LineStart+pattern+LineEnd,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100)),target,hn,an);
 }
 string? TranslateAnnotation(string value){
  if(value.Length==0)return "";
  var m=Regex.Match(value,@"\A (?<open><b>)?\((?<inner><b>)?(?<text>"+AnnotationText+@")(?<innerClose></b>)?\)(?<close></b>)?\z",RegexOptions.CultureInvariant);
  if(!m.Success || m.Groups["open"].Success!=m.Groups["close"].Success || m.Groups["inner"].Success!=m.Groups["innerClose"].Success || m.Groups["open"].Success&&m.Groups["inner"].Success)return null;
  string text=m.Groups["text"].Value;
  string? translated=TranslateCandidates(text);
  if(translated==null)return null;
  return value.Substring(0,m.Groups["text"].Index)+translated+value.Substring(m.Groups["text"].Index+text.Length);
 }
 string? TranslateCandidates(string text,int depth=0){
  if(text.Length==0 || text.Length>1024 || depth>16)return null;
  // A single balanced wrapper may surround an atom or the entire list.
  // Nested / mismatched wrappers and any other markup fail closed.
  if(text.StartsWith("<nobr>",StringComparison.Ordinal) && text.EndsWith("</nobr>",StringComparison.Ordinal)
     && text.IndexOf("<nobr>",6,StringComparison.Ordinal)<0 && text.IndexOf("</nobr>",StringComparison.Ordinal)==text.Length-7){
   var inner=TranslateCandidates(text.Substring(6,text.Length-13),depth+1);
   return inner==null?null:"<nobr>"+inner+"</nobr>";
  }
  if(text=="none")return "无";
  var tied=Regex.Match(text,@"\A(?<n>[0-9]{1,6}) tied\z",RegexOptions.CultureInvariant);
  if(tied.Success)return "并列："+tied.Groups["n"].Value;
  if(names.TryGetValue(text,out var name))return name;
  if(names.Values.Contains(text,StringComparer.Ordinal))return text;
  if(Regex.IsMatch(text,@"\A"+Number+@"\z"))return text;
  // Longest exact known names first. Separators are preserved, including comma groups
  // with slash alternatives; an unknown name leaves the complete authored line untouched.
  foreach(var separator in new[]{", ","/"," and "}){
   if(!text.Contains(separator,StringComparison.Ordinal))continue;
   // Split only outside a nobr span, preserving the native comma/slash grouping.
   var parts=new List<string>();int start=0;bool wrapped=false,invalid=false;
   for(int i=0;i<text.Length;){
    if(text.AsSpan(i).StartsWith("<nobr>")){if(wrapped){invalid=true;break;}wrapped=true;i+=6;continue;}
    if(text.AsSpan(i).StartsWith("</nobr>")){if(!wrapped){invalid=true;break;}wrapped=false;i+=7;continue;}
    if(text[i]=='<' || text[i]=='>'){invalid=true;break;}
    if(!wrapped && text.AsSpan(i).StartsWith(separator)){parts.Add(text.Substring(start,i-start));i+=separator.Length;start=i;}
    else i++;
   }
   if(invalid || wrapped)return null;
   if(parts.Count==0)continue;
   parts.Add(text.Substring(start));
   var translated=parts.Select(p=>TranslateCandidates(p,depth+1)).ToArray();
   if(translated.All(x=>x!=null))return string.Join(separator,translated);
  }
  return null;
 }
 string ReplaceBody(Match m,BodyRule rule){
  string value=rule.Target;
  for(int i=0;i<rule.AnnotationCount;i++){
   string? a=TranslateAnnotation(m.Groups["a"+i].Value);if(a==null)return m.Value;
   value=value.Replace(Slot("a",i),a);
  }
  for(int i=0;i<rule.HCount;i++)value=value.Replace(Slot("h",i),m.Groups["h"+i].Value.Replace(" minus ","减").Replace(" plus ","加"));
  value=value.Replace(Slot("x",0),m.Groups["live"].Value);
  return m.Groups["prefix"].Value+value;
 }
 static readonly Regex PowerPath=new(@"/Power Container/[0-9]{1,6}/UsePower-[A-Za-z0-9_]+-(?<card>[A-Za-z0-9_]+)/Label\z",RegexOptions.CultureInvariant);
 const string Heroes="AbsoluteZero|Bunker|CaptainCosmic|Fanatic|Haka|Legacy|Ra|Tachyon|Tempest|TheArgentAdept|TheWraith|Unity";
 static readonly Regex GrantedHeroPowerPath=new(@"\ACanvas/Main Panel/(?:(?:"+DynamicDisplayRules.InactiveHeroLayoutPattern+@")/)?(?<hero>"+Heroes+@")/Inner Panel/Character Card Container/\k<hero>Character/Foreground Elements/Power Container/[0-9]{1,6}/UsePower-\k<hero>-\k<hero>Character/Label\z",RegexOptions.CultureInvariant);
 static readonly string[] PowerLineEndings={"\r\n","\n","\r","\\r\\n","\\n",""};
 static readonly Regex IncapPath=new(@"\ACanvas/Main Panel/(?:(?:"+DynamicDisplayRules.InactiveHeroLayoutPattern+@")/)?(?<hero>"+Heroes+@")/Inner Panel/Foreground Elements/Incap Ability Container/Incap Ability Button\(Clone\)/Label\z",RegexOptions.CultureInvariant);
 const string Bullet="<size=70%><sprite name=\"BulletPoint\"></size><indent=1em>";
 const string Setup="<b><i>Setup</i></b>: ";
 public const string Glyphs="常见问题提交反馈前请先查看上方的和看板确认其中是否已有相关内容谢谢右键点击任意卡牌详细信息完整准备进阶演奏伴奏制造灭绝减加确定要放弃本局游戏吗点击一位英雄确定谁视为生命值最低者不会因此受到伤害牌库抽张先行动在场无法不可削减最高任何造成受到寒冷火焰能量近战投射精神闪电毒素光耀音波邪能";
 public RenderedDisplayRules(Catalog c,Dictionary<string,string> deckNames,Dictionary<string,string>? dynamicTemplates=null){
  catalog=c;
  // Cosmic Weapon explicitly grants this power to a Hero; the button is bound to the recipient.
  // Other gainGameText entries are reactions or event text, not permission to translate all bodies across cards.
  foreach(var e in c.Cards.Where(e=>e.Card=="CosmicWeapon" && e.Source=="This Hero deals 1 target 3 energy damage."))
   grantedHeroPowers.Add(e.Source,e.Target);
  foreach(var g in c.Display.Where(e=>e.ObjectName=="Title Label" && e.Mode=="exact").GroupBy(e=>e.Source,StringComparer.Ordinal))
   if(g.Select(e=>e.Target).Distinct(StringComparer.Ordinal).Count()==1)names[g.Key]=g.First().Target;
  foreach(var e in deckNames)names[e.Key]=e.Value;
  foreach(var g in names.GroupBy(p=>p.Key,StringComparer.OrdinalIgnoreCase))
   if(g.Select(p=>p.Value).Distinct(StringComparer.Ordinal).Count()==1)foldedNames[g.Key]=g.First().Value;
  namedDynamic=dynamicTemplates?.Count>0?new DynamicDisplayRules(dynamicTemplates,ResolveArgument):null;
  var tokens=new Dictionary<string,(string En,string Zh)>(StringComparer.Ordinal);
  var nameTokens=new HashSet<string>(StringComparer.Ordinal);
  foreach(var e in c.Display.Where(e=>e.ObjectName=="Title Label" && e.Card.EndsWith("Character",StringComparison.Ordinal) && deckNames.ContainsKey(e.Source)))
   {string token="{"+e.Card.Substring(0,e.Card.Length-9)+"}";tokens[token]=(e.Source,deckNames[e.Source]);nameTokens.Add(token);}
  foreach(var p in new[]{"Start","Play","Power","Draw","End","Incapacitated"}){
   string en="<nobr><b>"+p.ToUpperInvariant()+" PHASE</b></nobr>";
   tokens["{"+p+"}"]=(en,c.DisplayRules.Apply("Body Label","",en)??en);
  }
  tokens["{Flip}"]=("<sprite name=\"Flip\" color=#FFFFFF>","<sprite name=\"Flip\" color=#FFFFFF>");
  foreach(var p in new[]{("Perform","演奏"),("Accompany","伴奏"),("Fabricate","制造"),("Exterminate","灭绝")}){
   string en="<nobr><sprite name=\""+p.Item1+"\" color=#FFFFFF> <style=BoldItalic>"+p.Item1.ToUpperInvariant()+"</style></nobr>";
   tokens["{"+p.Item1+"Ability}"]=(en,en.Replace(">"+p.Item1.ToUpperInvariant()+"<",">"+p.Item2+"<"));
  }
  string h="<sprite name=\"H\" color=#000000>";
  tokens["{H}"]=(h,h);
  foreach(var n in new[]{1,2})foreach(var sign in new[]{"-","+"})
   tokens["{H "+sign+" "+n+"}"]=(h+(sign=="-"?" minus ":" plus ")+n,h+(sign=="-"?"减":"加")+n);
  string? Expand(string s,bool zh){
   if(Token.Matches(s).Any(m=>!tokens.ContainsKey(m.Value)))return null;
   return Token.Replace(s,m=>zh?tokens[m.Value].Zh:tokens[m.Value].En);
  }
  foreach(var g in c.Cards.SelectMany(e=>e.Source.Contains("{BR}",StringComparison.Ordinal)
    ?new[]{"\r\n","\n","\\r\\n"}.Select(br=>new CardEntry{Card=e.Card,Source=e.Source.Replace("{BR}",br),Target=e.Target.Replace("{BR}",br)})
    :new[]{e}).GroupBy(e=>e.Card,StringComparer.Ordinal)){
   var pairs=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
   var namePatterns=new List<(Regex Pattern,string[] Names)>();
   incapSources[g.Key]=new(StringComparer.Ordinal);
   foreach(var e in g){
    string? target=Expand(e.Target,true);if(target==null)continue;
    // A rendered H may be an engine-highlighted current value. Only replace
    // named captures; keep the complete live numeric/text spans byte-for-byte.
    if(Token.Matches(e.Target).Any(m=>nameTokens.Contains(m.Value))){
     var translatedNames=new List<string>();int offset=0;string pattern="";
     foreach(Match token in Token.Matches(e.Target)){
      pattern+=Regex.Escape(e.Target.Substring(offset,token.Index-offset));var value=tokens[token.Value];
      if(nameTokens.Contains(token.Value)){
       pattern+="(?<n"+translatedNames.Count+">"+Regex.Escape(value.En)+"|"+Regex.Escape(value.Zh)+")";translatedNames.Add(value.Zh);
      }else if(token.Value.StartsWith("{H",StringComparison.Ordinal))
       pattern+="(?:"+Regex.Escape(value.En).Replace(Regex.Escape(HeroSprite),HeroSpritePattern)+"|"+Regex.Escape(value.Zh).Replace(Regex.Escape(HeroSprite),HeroSpritePattern)+@"|<b>\*[+−-]?[0-9]{1,6}\*</b>)";
      else pattern+="(?:"+Regex.Escape(value.En)+"|"+Regex.Escape(value.Zh)+")";
      offset=token.Index+token.Length;
     }
     pattern+=Regex.Escape(e.Target.Substring(offset));
     namePatterns.Add((new Regex(LineStart+pattern+LineEnd,RegexOptions.CultureInvariant),translatedNames.ToArray()));
    }
    if(e.Source.StartsWith(Bullet,StringComparison.Ordinal) && e.Source.EndsWith("</indent>",StringComparison.Ordinal)){
     foreach(var candidate in new[]{Expand(e.Source.Substring(Bullet.Length,e.Source.Length-Bullet.Length-9),false),Expand(e.Target.Substring(Bullet.Length,e.Target.Length-Bullet.Length-9),false)})
      if(candidate!=null)incapSources[g.Key].Add(candidate);
    }
    // Keep the exact previous casing for archived display replay, scoped to this one card line.
    string? legacy=e.Card=="TurretMode" && e.Source=="+1 damage dealt by {Bunker}."?Expand("+1 Damage dealt by {Bunker}.",false):null;
    foreach(var source in new[]{Expand(e.Source,false),Expand(e.Target,false),legacy}){
     if(source==null || source==target)continue;
     if(!pairs.ContainsKey(source))pairs[source]=new(StringComparer.Ordinal);
     pairs[source].Add(target);
    }
   }
   parameterNames[g.Key]=namePatterns.ToArray();
   rules[g.Key]=pairs.Where(p=>p.Value.Count==1).OrderByDescending(p=>p.Key.Length).Select(p=>RenderedRule(p.Key,p.Value.Single())).ToArray();
  }
 }
 static readonly Dictionary<string,string> Damage=new(StringComparer.OrdinalIgnoreCase){
  ["cold"]="寒冷",["fire"]="火焰",["energy"]="能量",["melee"]="近战",["projectile"]="投射",["psychic"]="精神",["lightning"]="闪电",["toxic"]="毒素",["radiant"]="光耀",["sonic"]="音波",["infernal"]="邪能"};
 string? EffectTooltip(string source){
  // Bound EffectView.TooltipLabel only. Copy each signed amount without arithmetic or normalization.
  var m=Regex.Match(source,@"\A(?<n>[+−-][0-9]{1,6}) (?:(?<type>[a-z]+) )?damage dealt (?<direction>by|to) (?<name>[^<>\r\n]{1,200})\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success && (!m.Groups["type"].Success || Damage.ContainsKey(m.Groups["type"].Value)))
   return Name(m.Groups["name"].Value)+(m.Groups["direction"].Value.Equals("by",StringComparison.OrdinalIgnoreCase)?"造成的":"受到的")+
    (m.Groups["type"].Success?Damage[m.Groups["type"].Value]:"")+"伤害"+m.Groups["n"].Value;
  m=Regex.Match(source,@"\A(?<name>[^<>\r\n]{1,200}) is (?<open><b>)?immune(?<close></b>)? to damage dealt by (?<side>Hero|Villain|Environment) targets\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success && m.Groups["open"].Success==m.Groups["close"].Success){
   var side=m.Groups["side"].Value.ToLowerInvariant() switch {"hero"=>"英雄","villain"=>"反派",_=>"环境"};
   return Name(m.Groups["name"].Value)+m.Groups["open"].Value+"无法受到"+m.Groups["close"].Value+side+"目标造成的伤害";
  }
  m=Regex.Match(source,@"\A(?<name>[^<>\r\n]{1,200}) is (?<open><b>)?immune(?<close></b>)? to (?<type>all|[a-z]+) damage\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success && m.Groups["open"].Success==m.Groups["close"].Success && (m.Groups["type"].Value.Equals("all",StringComparison.OrdinalIgnoreCase) || Damage.ContainsKey(m.Groups["type"].Value)))
   return Name(m.Groups["name"].Value)+m.Groups["open"].Value+"无法受到"+m.Groups["close"].Value+(m.Groups["type"].Value.Equals("all",StringComparison.OrdinalIgnoreCase)?"任何":Damage[m.Groups["type"].Value])+"伤害";
  m=Regex.Match(source,@"\A(?<name>[^<>\r\n]{1,200}) (?<open><b>)?cannot deal(?<close></b>)? any damage\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success && m.Groups["open"].Success==m.Groups["close"].Success)
   return Name(m.Groups["name"].Value)+m.Groups["open"].Value+"无法造成"+m.Groups["close"].Value+"任何伤害";
  m=Regex.Match(source,@"\ADamage dealt by (?<name>[^<>\r\n]{1,200}) is (?<open><b>)?irreducible(?<close></b>)?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success && m.Groups["open"].Success==m.Groups["close"].Success)
   return Name(m.Groups["name"].Value)+"造成的伤害"+m.Groups["open"].Value+"不可削减"+m.Groups["close"].Value;
  m=Regex.Match(source,@"\A(?<name>[^<>\r\n]{1,200}) has no game text\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(m.Success)return Name(m.Groups["name"].Value)+"的规则文本视为空白";
  return null;
 }
 // Names and style definitions verified in this build's default TMP stylesheet.
 // A style can select a different font from TMP_Text.font; that font needs its own CJK fallback.
 public static string EmphasizeCardHeadings(string source){
  // Only complete heading styles; body occurrences of these words remain unchanged.
  source=Regex.Replace(source,@"(?<prefix><style=AbilityHeading><sprite name=""(?:Perform|Accompany|Fabricate|Exterminate)""> )(?<label>演奏|伴奏|制造|灭绝)(?<suffix></style>)",m=>m.Groups["prefix"].Value+"<b>"+m.Groups["label"].Value+"</b>"+m.Groups["suffix"].Value,RegexOptions.CultureInvariant);
  return Regex.Replace(source,@"<style=PowerHeading>(?<label>异能[:：])(?<space> ?)</style>",m=>"<style=PowerHeading><b>"+m.Groups["label"].Value+"</b>"+m.Groups["space"].Value+"</style>",RegexOptions.CultureInvariant);
 }
 public static string[] RequiredInlineFonts(string source){
  if(!DisplayScope.ContainsHan(source))return Array.Empty<string>();
  var fonts=new HashSet<string>(StringComparer.Ordinal);
  foreach(var style in new[]{"AbilityHeading","PowerHeading","ReactionHeading"})
   if(source.Contains("<style="+style+">",StringComparison.Ordinal))fonts.Add("AvenirNextLTPro-HeavyCn");
  if(source.Contains("<style=BoldItalic>",StringComparison.Ordinal))fonts.Add("AvenirNextLTPro-Bold");
  if(source.Contains("<style=Keywords>",StringComparison.Ordinal))fonts.Add("AstounderSquaredBB-Bold");
  foreach(var style in new[]{"StartPhase","PlayPhase","PowerPhase","DrawPhase","EndPhase","PowerTitle","C1","C2"})
   if(source.Contains("<style="+style+">",StringComparison.Ordinal))fonts.Add("AvengeanceMightiestAvenger");
  return fonts.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
 }
 public static bool IsInsetNewGameRating(string path,string obj,string text){
  if(obj!="Rating Label")return false;
  string? prefix=path switch {
   "Canvas/Main Panel/Environment/Selected Area/Fade Panel/Rating Label"=>"危险度",
   "Canvas/Main Panel/Villain/Selected Area/Fade Panel/Rating Label"=>"难度",_=>null};
  return prefix!=null && Regex.IsMatch(text,@"\A"+prefix+@"[:：] ?[0-9]{1,6}\z",RegexOptions.CultureInvariant);
 }
 public static bool IsInsetNewGameSection(string path,string obj,string text)=>obj=="Title Label" &&
  ((path=="Canvas/Main Panel/Villain/Selected Area/Fade Panel/Title Label" && text=="反派") ||
   (path=="Canvas/Main Panel/Environment/Selected Area/Fade Panel/Title Label" && text=="环境"));
 public static bool IsPowerButton(string path,string card,bool inCard,bool button){
  if(!inCard || !button || card.Length==0 ||
   (!path.StartsWith("Canvas/Main Panel/",StringComparison.Ordinal) && !path.StartsWith("Full Card Canvas/Full Card Panel/",StringComparison.Ordinal)))return false;
  var m=PowerPath.Match(path);return m.Success && m.Groups["card"].Value==card;
 }
 string ResolveArgument(string s){
  var prefix=Regex.Match(s,@"\A<b>(?<name>[^<>\r\n]+):</b> \z");
  return prefix.Success?"<b>"+Name(prefix.Groups["name"].Value)+":</b> ":Name(s);
 }
 string Name(string s){
  if(names.TryGetValue(s,out var exact))return exact;
  // Only a complete known name field. Ambiguous case-folded names stay unchanged.
  return foldedNames.TryGetValue(s,out var folded)?folded:s;
 }
 string? NemesisName(string s){
  string plain=Regex.Replace(s,@"\A<b>(.*)</b>\z","$1");
  var values=names.Where(p=>string.Equals(p.Key,plain,StringComparison.OrdinalIgnoreCase)).Select(p=>p.Value).Distinct().ToArray();
  return values.Length==1?values[0]:null;
 }
 string? NemesisTooltip(string source){
  var m=Regex.Match(source,@"\AAny time (?<a>(?:<b>)?[^<>\r\n]{1,200}(?:</b>)?) and (?<b>(?:<b>)?[^<>\r\n]{1,200}(?:</b>)?) deal damage to one another, that damage is increased by \+1\.?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  if(!m.Success)return null;
  string? a=NemesisName(m.Groups["a"].Value),b=NemesisName(m.Groups["b"].Value);
  return a==null||b==null?null:a+"与"+b+"相互造成伤害时，该伤害+1。";
 }
 public static string? UpdatedUi(string path,string obj,string source,bool inCard){
  if(obj=="Text" && source=="FAQ" && (path=="Canvas/Buttons & News/FAQ Button/Text" || path=="Canvas/Main Panel/NavButtons/FAQ Button/Text" || path=="Canvas/Main Panel/NavButtons Top/FAQ Button/Text"))return "常见问题";
  if(obj=="Text (TMP)" && path=="Overlay Canvas/Beta Feedback Panel/Panel/Form Panel/Text (TMP)" && source=="Before sending feedback, please check the FAQ and Trello Board above to see if it's already covered. Thanks! ")return "提交反馈前，请先查看上方的常见问题和 Trello 看板，确认其中是否已有相关内容。谢谢！ ";
  if(obj=="Hint Label" && source=="Right click any card for more information." && path=="Canvas/Main Panel/Button Panel/Left/Hint Box/Hint Label")return "右键点击任意卡牌，查看详细信息。";
  if(obj=="Hint Label" && source=="Right click for full card" && path.EndsWith("/Tooltip/Hint Label",StringComparison.Ordinal) && (inCard || path is "Character Card View/Tooltip/Hint Label" or "Villain Character Card View/Tooltip/Hint Label" or "End Game Villain Character Card View/Tooltip/Hint Label"))return "右键查看完整卡牌";
  return null;
 }
 public string? Apply(string path,string obj,string card,bool inCard,bool button,string source,string? previous=null,bool effectTooltip=false,bool buttonLabel=false,bool nemesisTooltip=false,bool boundFullBody=false){
  var ui=UpdatedUi(path,obj,source,inCard);if(ui!=null)return ui;
  string result=previous??source;
  // Historical cardButtonCandidate is not proof of an actual Button; use the new explicit identity.
  var stable=button ? namedDynamic?.ApplyStableButton(obj,buttonLabel,source) : null;
  if(stable!=null)return stable;
  if(inCard && button && buttonLabel && obj=="Label"){
   var damageType=DynamicDisplayRules.ApplyDamageTypeButton(path,source);
   if(damageType!=null)return damageType;
  }
  if(nemesisTooltip)return NemesisTooltip(source)??previous;
  if(effectTooltip)return EffectTooltip(source)??previous;
  if(inCard && button && obj=="Label"){
   var granted=GrantedHeroPowerPath.Match(path);
   if(granted.Success && card==granted.Groups["hero"].Value+"Character"){
    foreach(var e in grantedHeroPowers)foreach(var ending in PowerLineEndings)
     foreach(var heading in new[]{"POWER: ","异能: "}){
      string before="<style=PowerHeading>"+heading+"</style><style=PowerBody>";
      if(source==before+e.Key+ending+"</style>")
       return "<style=PowerHeading>异能: </style><style=PowerBody>"+e.Value+ending+"</style>";
     }
   }
  }
  if(!inCard){
   result=namedDynamic?.Apply(path,source)??result;
   var incap=IncapPath.Match(path);
   if(obj=="Label" && incap.Success){
    string hero=incap.Groups["hero"].Value+"Character";
    if(incapSources.TryGetValue(hero,out var allowed) && allowed.Contains(source)){
     foreach(var e in rules[hero])result=e.Pattern.Replace(result,m=>ReplaceBody(m,e));
     result=catalog.DisplayRules.Apply("Body Label",hero,result)??result;
    }
   }
  }
  if(inCard && button && obj=="Label" && rules.ContainsKey(card) &&
   (path.StartsWith("Canvas/Main Panel/",StringComparison.Ordinal) || path.StartsWith("Full Card Canvas/Full Card Panel/",StringComparison.Ordinal))){
   var ability=Regex.Match(path,@"/Select Effect Container/[0-9]{1,6}/UseAbility-(?<ability>Perform|Accompany|Fabricate|Exterminate)-(?<card>[A-Za-z0-9_]+)-[0-9]{1,6}-[^\r\n]+/Label\z");
   if(ability.Success && ability.Groups["card"].Value==card){
    string a=ability.Groups["ability"].Value;
    string label="<nobr><sprite name=\""+a+"\" color=#FFFFFF> <style=BoldItalic>"+a.ToUpperInvariant()+"</style></nobr>";
    if(source==label)return source.Replace(">"+a.ToUpperInvariant()+"<",">"+(a switch {"Perform"=>"演奏","Accompany"=>"伴奏","Fabricate"=>"制造",_=>"灭绝"})+"<");
   }
  }
  if(inCard && rules.TryGetValue(card,out var entries) &&
    (obj is "Body Label" or "Setup Label" or "Advanced Label" || IsPowerButton(path,card,inCard,button))){
   // Apply on the unmodified input before phase labels change template expansion text.
   result=source;
   foreach(var e in entries)result=e.Pattern.Replace(result,m=>ReplaceBody(m,e));
   foreach(var e in parameterNames[card])result=e.Pattern.Replace(result,m=>{
    string value=m.Value;for(int i=e.Names.Length-1;i>=0;i--){var field=m.Groups["n"+i];int start=field.Index-m.Index;value=value.Substring(0,start)+e.Names[i]+value.Substring(start+field.Length);}return value;
   });
   foreach(var ability in new[]{("Perform","演奏"),("Accompany","伴奏"),("Fabricate","制造"),("Exterminate","灭绝")}){
    string heading="<style=AbilityHeading><sprite name=\""+ability.Item1+"\"> "+ability.Item1.ToUpperInvariant()+"</style>";
    result=result.Replace(heading,heading.Replace(" "+ability.Item1.ToUpperInvariant()+"</style>"," "+ability.Item2+"</style>"));
   }
   result=result.Replace("<style=ReactionHeading>REACTION: </style>","<style=ReactionHeading>反应: </style>");
   if(obj=="Setup Label" && result.StartsWith(Setup,StringComparison.Ordinal))result="<b><i>准备</i></b>: "+result.Substring(Setup.Length);
   result=catalog.DisplayRules.Apply(IsPowerButton(path,card,inCard,button)?"Body Label":obj,card,result)??result;
   // The keyword banner overlaps the opening rule on both Omnitron faces.
   // Reserve one display line only at this reviewed opening; retain the source newline encoding.
   const string omnitronOpening="全能智创生命值为0且为场上唯一装置牌时，英雄才能获胜。";
   if(card=="OmnitronCharacter" && obj=="Body Label" && result.StartsWith(omnitronOpening,StringComparison.Ordinal))
    result=(source.Contains("\\r\\n",StringComparison.Ordinal)?"\\r\\n":source.Contains("\r\n",StringComparison.Ordinal)?"\r\n":"\n")+result;
   // Recharge Mode: seven lines overrun the full-card rules box with the CJK font.
   // Scope to the reviewed full body; preserve text, phase sprites, font size and newline bytes.
   const string rechargeBody="你无法使用异能。\n<voffset=-0.3em><space=-1em><sprite name=\"StartPhase\"><space=.5em><style=StartPhase>开始阶段</style></voffset>\n破坏此牌。\n<voffset=-0.3em><space=-1em><sprite name=\"DrawPhase\"><space=.5em><style=DrawPhase>抽牌阶段</style></voffset>\n你可以额外抽4张牌。\n<voffset=-0.3em><space=-1em><sprite name=\"EndPhase\"><space=.5em><style=EndPhase>结束阶段</style></voffset>\n将任意数量的手牌置于场上的任意军械牌下。\n";
   if(card=="RechargeMode" && obj=="Body Label" &&
      (boundFullBody || ((path.StartsWith("Canvas/",StringComparison.Ordinal) || path.StartsWith("Full Card Canvas/Full Card Panel/",StringComparison.Ordinal)) &&
      Regex.IsMatch(path,@"/CardView RechargeMode-[0-9]+ FullCardFront(?: \(Temporary\))?/Body Box/Body Label\z"))) &&
      result.Replace("\\r\\n","\n").Replace("\\n","\n").Replace("\r\n","\n").Replace("\r","\n")==rechargeBody)
    result="<line-height=100%>"+result+"</line-height>";
   // Pushing the Limits has a power followed by three phase headings.
   // Compare the complete reviewed text without decoration; preserve all original markup on output.
   if(card=="PushingTheLimits" && obj=="Body Label" && !result.Contains("<line-height=",StringComparison.Ordinal) &&
      (boundFullBody || ((path.StartsWith("Canvas/",StringComparison.Ordinal) || path.StartsWith("Full Card Canvas/Full Card Panel/",StringComparison.Ordinal)) &&
      Regex.IsMatch(path,@"/CardView PushingTheLimits-[0-9]+ FullCardFront(?: \(Temporary\))?/Body Box/Body Label\z")))){
    string plain=Regex.Replace(result,@"<[^<>]*>","").Replace("\\r\\n","\n").Replace("\\n","\n").Replace("\r\n","\n").Replace("\r","\n");
    plain=string.Join("\n",plain.Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0));
    const string reviewed="异能: 快子对1个目标造成3点近战伤害。破坏此牌。\n开始阶段\n快子对自己造成2点固定火焰伤害。\n出牌阶段\n本阶段你可以额外打出1张牌。\n抽牌阶段\n本阶段你可以额外抽1张牌。";
    if(plain==reviewed)result="<line-height=110%>"+result+"</line-height>";
   }
   if(result==source)result=previous??source;
  }
  if(inCard && obj=="Advanced Heading Label"){
   // Native decoration is preserved, including its phase heading on the next line.
   result=Regex.Replace(result,@"\A(?<open><size=75%>)?<i>Advanced\.\.\.</i>(?<close></size>)?(?=\r?\n|\z)",m=>
    m.Groups["open"].Success==m.Groups["close"].Success?m.Groups["open"].Value+"<i>进阶……</i>"+m.Groups["close"].Value:m.Value);
  }
  if(!inCard && obj=="Abandon Label" && path=="Overlay Canvas/Abandon Panel/Panel/Abandon Label" && source=="Are you sure you want to abandon your game in progress?")
   result="确定要放弃本局游戏吗？";
  if(!inCard && path==SurfaceProbeRules.HintPath){
   var regain=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click a target to regain HP\.\z");
   if(regain.Success)result=regain.Groups["prefix"].Value+"点击一个目标，使其恢复生命值。";
   var ongoing=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click the hero who is considered to have the most Ongoing cards in play\.\z");
   if(ongoing.Success)result=ongoing.Groups["prefix"].Value+"点击视为场上持续牌最多的英雄。";
   var m=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click (?<kind>a Hero|a target) to determine which has the (?<order>lowest|highest) HP(?<safe> \(will not be dealt damage\))?\.\z");
   if(m.Success && result==source)result=m.Groups["prefix"].Value+"点击"+(m.Groups["kind"].Value=="a Hero"?"一位英雄":"一个目标")+"，确定谁视为生命值最"+(m.Groups["order"].Value=="highest"?"高":"低")+"者"+(m.Groups["safe"].Success?"（不会因此受到伤害）":"")+"。";
   var immune=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click a target to make it immune to damage\.\z");
   if(immune.Success)result=immune.Groups["prefix"].Value+"点击一个目标，使其无法受到伤害。";
   var first=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click a card in play to act first\.\z");
   if(first.Success)result=first.Groups["prefix"].Value+"点击一张在场的牌，让其先行动。";
   var draw=Regex.Match(source,@"\A(?<prefix><b>[^<>\r\n]+:</b> )?Click (?<owner>[^<>\r\n]{1,200})'s deck to draw a card\.\z");
   if(draw.Success)result=draw.Groups["prefix"].Value+"点击"+Name(draw.Groups["owner"].Value)+"的牌库，抽一张牌。";
   // Translate only the complete source-name field of a recognized hint.
   if(result!=source)result=Regex.Replace(result,@"\A<b>(?<name>[^<>\r\n]+):</b> ",m=>"<b>"+Name(m.Groups["name"].Value)+":</b> ");
  }
  if(!inCard && previous!=null && (path==DynamicDisplayRules.DescriptionPath ||
    path.StartsWith("Canvas/Revealed Cards Manager/[RevealCardsAction: Source=",StringComparison.Ordinal) && path.EndsWith("]/Title Label",StringComparison.Ordinal))){
   var m=Regex.Match(source,@"\A(?<name>[^<>\r\n]+) (drew|revealed|played|discovered|summoned|collected):\z");
   if(m.Success && result.StartsWith(m.Groups["name"].Value,StringComparison.Ordinal))
    result=Name(m.Groups["name"].Value)+result.Substring(m.Groups["name"].Length);
  }
  if(inCard && obj=="Body Label")result=EmphasizeCardHeadings(result);
  return result==source?null:result;
 }
}
