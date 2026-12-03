using System.Runtime.InteropServices;
namespace SotM2Chinese;
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate void NativeTextCall(nint self,nint argument,int start,int length,nint method);
internal readonly record struct NativeTextSlice(nint Argument,int Start,int Length,object? Lifetime=null);
internal static class NativeTextDispatch {
 internal static void Invoke(NativeTextCall original,nint self,nint argument,int start,int length,nint method,
   Func<nint,nint,int,int,NativeTextSlice> transform,Action<Exception> failed){
  var selected=new NativeTextSlice(argument,start,length);
  try {selected=transform(self,argument,start,length);}
  catch(Exception e){try{failed(e);}catch{ /* Logging must not block the original call. */ }}
  // Never retry the native call, even if it throws. Keep a replacement wrapper alive through it.
  try{original(self,selected.Argument,selected.Start,selected.Length,method);}
  finally{GC.KeepAlive(selected.Lifetime);}
 }
}
