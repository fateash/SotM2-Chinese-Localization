using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using TMPro;
namespace SotM2Chinese;
internal static class CardBuilderNativeInput {
 const int Rva=0x25c34e0;
 const string GameHash="6e68b891563a3445f8b9f13b55619cb02bbb7fa56ffd31052fba2d3b8481c4e8";
 const string MetadataHash="107e74c3a9a232d142c4f99f6ee4df74d65d13f7c0ec1b64e7246954b34d1c82";
 static readonly byte[] Prologue=Convert.FromHexString("48895c240848896c24104889742418574154415541564157");
 static INativeDetour? detour;
 static NativeTextCall original=null!;
 static readonly NativeTextCall Callback=Input;
 static readonly Func<nint,nint,int,int,NativeTextSlice> TransformCall=Transform;
 static readonly Action<Exception> Failure=e=>Plugin.Once("native-builder-error","CARD_BUILDER_NATIVE_FALLBACK "+e);
 static string Hash(string path){using var stream=File.OpenRead(path);using var sha=SHA256.Create();return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();}
 internal static void Install(){
  if(detour!=null)return;
  if(!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture!=Architecture.X64)throw new PlatformNotSupportedException("Pinned Windows x64 TMP entry only");
  using var process=Process.GetCurrentProcess();
  var module=process.Modules.Cast<ProcessModule>().Single(x=>string.Equals(Path.GetFileName(x.FileName),"GameAssembly.dll",StringComparison.OrdinalIgnoreCase));
  var modulePath=module.FileName??throw new InvalidDataException("GameAssembly path unavailable");
  var root=Path.GetDirectoryName(modulePath)!;
  if(Hash(modulePath)!=GameHash || Hash(Path.Combine(root,"Sentinels2_Data/il2cpp_data/Metadata/global-metadata.dat"))!=MetadataHash)
   throw new InvalidDataException("Native text hook requires exact Build 27076461");
  if(Rva<=0 || Rva+Prologue.Length>module.ModuleMemorySize)throw new InvalidDataException("Native text entry outside module");
  nint address=module.BaseAddress+Rva;
  var actual=new byte[Prologue.Length];Marshal.Copy(address,actual,0,actual.Length);
  if(!actual.SequenceEqual(Prologue))throw new InvalidDataException("Native text entry bytes changed or already hooked");
  detour=INativeDetour.CreateAndApply(address,Callback,out original);
  Diagnostics.Info("CARD_BUILDER_NATIVE_HOOK_INSTALLED revision=5 RVA=0x25c34e0 exact-build-and-prologue pointer-int-arguments-only");
 }
 static NativeTextSlice Transform(nint self,nint argument,int start,int length){
  Plugin.Once("native-builder-enter","CARD_BUILDER_NATIVE_ENTER revision=5");
  if(self==0 || argument==0 || !Plugin.Chinese)return new(argument,start,length);
  var text=Il2CppObjectPool.Get<TMP_Text>(self);
  var builder=new Il2CppSystem.Text.StringBuilder(argument);
  Plugin.CardBuilderStringInput(text,ref builder,ref start,ref length);
  return new(builder.Pointer,start,length,builder);
 }
 static void Input(nint self,nint argument,int start,int length,nint method)=>
  NativeTextDispatch.Invoke(original,self,argument,start,length,method,TransformCall,Failure);
}
