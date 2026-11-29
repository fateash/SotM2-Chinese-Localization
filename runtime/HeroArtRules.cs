namespace SotM2Chinese;
internal static class HeroArtRules {
 internal static readonly IReadOnlyDictionary<string,(int Width,int Height)> Sizes = new Dictionary<string,(int,int)>(StringComparer.Ordinal) {
  ["deckback/LegacyDeckBack"]=(1505,2048),
  ["thumbnail/LegacyDeckBack"]=(600,600),
  ["deckback/TachyonDeckBack"]=(1505,2048),
  ["thumbnail/TachyonDeckBack"]=(600,600),
  ["deckback/TheArgentAdeptDeckBack"]=(1505,2048),
  ["thumbnail/TheArgentAdeptDeckBack"]=(512,512),
  ["deckback/BunkerDeckBack"]=(1505,2048),
  ["thumbnail/BunkerDeckBack"]=(600,600),
  ["deckback/TheWraithDeckBack"]=(1505,2048),
  ["thumbnail/TheWraithDeckBack"]=(600,600),
  ["deckback/AbsoluteZeroDeckBack"]=(1505,2048),
  ["thumbnail/AbsoluteZeroDeckBack"]=(600,600),
  ["deckback/RaDeckBack"]=(1505,2048),
  ["thumbnail/RaDeckBack"]=(600,600),
  ["deckback/HakaDeckBack"]=(1505,2048),
  ["thumbnail/HakaDeckBack"]=(600,600),
  ["deckback/FanaticDeckBack"]=(1505,2048),
  ["thumbnail/FanaticDeckBack"]=(600,600),
  ["deckback/UnityDeckBack"]=(1505,2048),
  ["thumbnail/UnityDeckBack"]=(512,512),
  ["deckback/TempestDeckBack"]=(1505,2048),
  ["thumbnail/TempestDeckBack"]=(600,600),
  ["deckback/CaptainCosmicDeckBack"]=(1505,2048),
  ["thumbnail/CaptainCosmicDeckBack"]=(600,600),
  ["front/LegacyCharacter"]=(1200,2030),
  ["front/TachyonCharacter"]=(1200,2030),
  ["front/TheArgentAdeptCharacter"]=(1200,2030),
  ["front/BunkerCharacter"]=(1200,2030),
  ["front/TheWraithCharacter"]=(1200,2030),
  ["front/AbsoluteZeroCharacter"]=(1200,2030),
  ["front/RaCharacter"]=(1200,2030),
  ["front/HakaCharacter"]=(1200,2030),
  ["front/FanaticCharacter"]=(1200,2030),
  ["front/UnityCharacter"]=(1200,2030),
  ["front/TempestCharacter"]=(1200,2030),
  ["front/CaptainCosmicCharacter"]=(1200,2030),
 };
 internal static bool Known(string name,bool logo)=>!logo && (Sizes.ContainsKey("front/"+MainSource(name)) || Sizes.ContainsKey("deckback/"+name));
 // Only the twelve static base fronts may carry Unity's single atlas clone suffix.
 // No aliases for FirstAppearance, CharacterBack, animations, or independent logos.
 internal static string MainSource(string name){
  const string suffix="(Clone)";
  if(name.EndsWith(suffix,StringComparison.Ordinal)){
   var source=name[..^suffix.Length];
   if(Sizes.ContainsKey("front/"+source))return source;
  }
  return name;
 }
 internal static string? Resolve(string expected,string actual,bool logo,bool bound,bool deckBack,bool fullCard,float width,float height){
  if(logo || !bound || !string.Equals(expected,MainSource(actual),StringComparison.Ordinal))return null;
  string front="front/"+expected;
  if(Sizes.TryGetValue(front,out var native))
   return !deckBack && width==native.Width && height==native.Height?front:null;
  if(!deckBack)return null;
  string key=(fullCard?"deckback/":"thumbnail/")+expected;
  return Sizes.TryGetValue(key,out var size) && width==size.Width && height==size.Height?key:null;
 }
}
