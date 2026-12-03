using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
// Inputs are disposable test directories: the actual guard writes its own diagnostic log.
if(args.Length!=5)throw new ArgumentException("repository runtime current-game old-game mixed-game");
var compatibility=JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0],"release/build-compatibility.json"))).RootElement;
var game=JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0],"release/runtime-lock.json"))).RootElement.GetProperty("gameFiles");
var loader=compatibility.GetProperty("loaderGuard");var field=compatibility.GetProperty("fieldHook");
string Dll(JsonElement e)=>Path.GetFullPath(Path.Combine(args[1],e.GetProperty("file").GetString()));
MethodDefinition Method(AssemblyDefinition a,JsonElement e)=>a.MainModule.GetType(e.GetProperty("type").GetString()).Methods.Single(m=>m.Name==e.GetProperty("method").GetString());
using(var a=AssemblyDefinition.ReadAssembly(Dll(loader))){
 var strings=Method(a,loader).Body.Instructions.Where(i=>i.OpCode==OpCodes.Ldstr).Select(i=>(string)i.Operand).ToArray();
 foreach(var h in game.EnumerateObject())if(!strings.Contains(h.Value.GetString().ToUpperInvariant()))throw new Exception("Actual loader method has stale hash: "+h.Name);
}
using(var a=AssemblyDefinition.ReadAssembly(Dll(field))){
 int expected=Convert.ToInt32(field.GetProperty("rva").GetString(),16);
 if(!Method(a,field).Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldc_I4 && (int)i.Operand==expected))throw new Exception("Actual field method has stale RVA");
}
bool Guard(string directory){
 var context=new AssemblyLoadContext(Guid.NewGuid().ToString(),true);
 try{var a=context.LoadFromAssemblyPath(Dll(loader));var m=a.GetType(loader.GetProperty("type").GetString(),true).GetMethod(loader.GetProperty("method").GetString(),BindingFlags.Static|BindingFlags.NonPublic);return (bool)m.Invoke(null,new object[]{Path.GetFullPath(directory)});}
 finally{context.Unload();}
}
if(!Guard(args[2]) || Guard(args[3]) || Guard(args[4]))throw new Exception("Current/old/mixed guard execution failed");
var missing=Path.Combine(Path.GetTempPath(),"sotm2-guard-"+Guid.NewGuid());Directory.CreateDirectory(missing);
try{if(Guard(missing))throw new Exception("Missing game accepted");}finally{Directory.Delete(missing,true);}
Console.WriteLine("ACTUAL_GUARD_PASS: current accepted; old/mixed/missing rejected; field-hook method RVA verified. Not a Windows game launch.");
