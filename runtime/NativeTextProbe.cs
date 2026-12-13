#if SOTM_DIAGNOSTICS
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using BepInEx.Unity.IL2CPP.Hook;
using Handelabra.Sentinels2.View;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using TMPro;

namespace SotM2Chinese;

// Windows x64, 27076461 only. Return the original pointer and forward every argument,
// including the hidden MethodInfo. Never re-evaluate game text to obtain a sample.
internal static class NativeTextProbe {
    private const int MaxText = 3072;
    private static readonly object Gate = new();
    private static readonly List<object> Roots = new();
    private static readonly Dictionary<nint,int> Ids = new();
    private static readonly Dictionary<string,long> Counts = new();
    private static readonly HashSet<string> Errors = new();
    private static readonly string Session = Guid.NewGuid().ToString("N");
    private static readonly HashSet<string> Entered = new();
    private static long sequence, callNumber;
    private static volatile bool enabled;
    [ThreadStatic] private static long parent;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint Hint(nint self, nint activation, nint method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint Body(nint card, nint textController, nint text, byte resolveH,
        nint color, byte ignoreH, byte removeDiacritics, byte whiteH, nint method);
    // Both damage methods save DX as a word. The caller puts HasValue in DL and Value in DH.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint Damage(nint self, ushort past, nint method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate nint Friendly(nint self, byte past, nint method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void CardEffect(nint self, nint card, nint method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void DirectionEffect(nint self, nint card, byte deals, nint method);
    // Nullable enum arguments occupy one eight-byte slot each. Forward the entire slot.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void Immunity(nint self, nint card, ulong damageType, ulong deckType, nint method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void Amount(nint self, nint card, byte deals, int amount, ulong damageType, nint method);

    internal static void Install() {
        try {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException();
            using var stream = typeof(NativeTextProbe).Assembly.GetManifestResourceStream("native-text-27076461.json");
            using var doc = JsonDocument.Parse(stream!);
            var root = doc.RootElement;
            using var process = Process.GetCurrentProcess();
            var module = process.Modules.Cast<ProcessModule>().Single(m =>
                string.Equals(Path.GetFileName(m.FileName), "GameAssembly.dll", StringComparison.OrdinalIgnoreCase));
            var folder = Path.GetDirectoryName(module.FileName)!;
            foreach (var file in root.GetProperty("files").EnumerateObject()) {
                using var input = File.OpenRead(Path.Combine(folder, file.Name));
                using var sha = SHA256.Create();
                if (!Convert.ToHexString(sha.ComputeHash(input)).Equals(file.Value.GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Build mismatch: " + file.Name);
            }
            var entries = root.GetProperty("entries").EnumerateArray().ToArray();
            if (entries.Length != 23 || entries.Select(e => e.GetProperty("rva").GetInt32()).Distinct().Count() != entries.Length)
                throw new InvalidDataException("Unexpected native entry set");
            enabled = true;
            Write("setup", new { status = "build-verified", version = "0.1.55-diag.1", build = "27076461", expected = entries.Length });
            foreach (var entry in entries) {
                var name = entry.GetProperty("name").GetString()!;
                var family = entry.GetProperty("family").GetString()!;
                try {
                    var rva = entry.GetProperty("rva").GetInt32();
                    var bytes = Convert.FromHexString(entry.GetProperty("prologue").GetString()!);
                    if (rva <= 0 || rva > module.ModuleMemorySize - bytes.Length) throw new InvalidDataException("Invalid entry");
                    nint address = module.BaseAddress + rva;
                    var actual = new byte[bytes.Length];
                    Marshal.Copy(address, actual, 0, actual.Length);
                    if (!actual.SequenceEqual(bytes)) throw new InvalidDataException("Entry changed or already patched");
                    Attach(address, name, family);
                    Write("hook", new { name, family, status = "installed" });
                } catch (Exception ex) {
                    Write("hook", new { name, family, status = "failed", error = ex.GetType().Name, message = ex.Message });
                }
            }
        } catch (Exception ex) { Error("setup", ex); }
    }

    private sealed class Hook<T> where T : Delegate {
        internal T Original = null!;
        internal T Callback = null!;
        internal INativeDetour? Handle;
    }

    private static void Bind<T>(nint address, Func<Hook<T>,T> make) where T : Delegate {
        var hook = new Hook<T>();
        hook.Callback = make(hook);
        Roots.Add(hook);
        hook.Handle = INativeDetour.CreateAndApply(address, hook.Callback, out hook.Original);
    }

    private static void Attach(nint address, string name, string family) {
        switch (family) {
            case "hint":
                Bind<Hint>(address, hook => (self, activation, method) => {
                    using var scope = new Scope(name);
                    var result = hook.Original(self, activation, method);
                    Returned(name, family, scope, result, activation);
                    return result;
                });
                break;
            case "body":
                Bind<Body>(address, hook => (card, controller, text, resolve, color, ignore, accents, white, method) => {
                    using var scope = new Scope(name);
                    var result = hook.Original(card, controller, text, resolve, color, ignore, accents, white, method);
                    try {
                        if (Sample(name, 16384)) {
                            string? template = Read(text), output = Read(result);
                            Write(family, new { name, scope.call, scope.outer, card = Token(card), gameText = Token(controller),
                                template = Clip(template), result = Clip(output), resolveH = resolve != 0, ignoreH = ignore != 0,
                                removeDiacritics = accents != 0, useWhiteH = white != 0, hexColor = Clip(Read(color)),
                                truncated = template?.Length > MaxText || output?.Length > MaxText });
                        }
                    } catch (Exception ex) { Error(name, ex); }
                    return result;
                });
                break;
            case "damage":
                Bind<Damage>(address, hook => (self, past, method) => {
                    using var scope = new Scope(name);
                    var result = hook.Original(self, past, method);
                    Returned(name, family, scope, result, self, (past & 255) == 0 ? null : (past >> 8) != 0);
                    return result;
                });
                break;
            case "friendly":
                Bind<Friendly>(address, hook => (self, past, method) => {
                    using var scope = new Scope(name);
                    var result = hook.Original(self, past, method);
                    Returned(name, family, scope, result, self, past != 0);
                    return result;
                });
                break;
            case "effect" when name == "EffectView.ConfigureImmuneToDamage":
                Bind<Immunity>(address, hook => (self, card, type, deck, method) => {
                    using var scope = new Scope(name);
                    hook.Original(self, card, type, deck, method);
                    Effect(name, scope, self, card, damageType: EnumValue(type), deckType: EnumValue(deck));
                });
                break;
            case "effect" when name == "EffectView.ConfigureDamageAmount":
                Bind<Amount>(address, hook => (self, card, deals, amount, type, method) => {
                    using var scope = new Scope(name);
                    hook.Original(self, card, deals, amount, type, method);
                    Effect(name, scope, self, card, deals != 0, amount, EnumValue(type));
                });
                break;
            case "effect" when name == "EffectView.ConfigureIrreducibleDamage":
                Bind<DirectionEffect>(address, hook => (self, card, deals, method) => {
                    using var scope = new Scope(name);
                    hook.Original(self, card, deals, method);
                    Effect(name, scope, self, card, deals != 0);
                });
                break;
            case "effect" when name is "EffectView.ConfigureNoGameText" or "EffectView.ConfigureCannotDealDamage":
                Bind<CardEffect>(address, hook => (self, card, method) => {
                    using var scope = new Scope(name);
                    hook.Original(self, card, method);
                    Effect(name, scope, self, card);
                });
                break;
            default: throw new InvalidDataException("Unknown signature");
        }
    }

    private readonly struct Scope : IDisposable {
        public long call { get; }
        public long outer { get; }
        public Scope(string name) {
            outer = parent;
            call = Interlocked.Increment(ref callNumber);
            parent = call;
            try {
                lock (Gate) {
                    if (Entered.Add(name)) Write("enter", new { name, call, outer });
                }
            } catch (Exception ex) { Error(name, ex); }
        }
        public void Dispose() => parent = outer;
    }

    private static int? EnumValue(ulong raw) => (raw & 255) == 0 ? null : unchecked((int)(raw >> 32));
    private static string? Read(nint ptr) => ptr == 0 ? null : IL2CPP.Il2CppStringToManaged(ptr);
    private static string? Clip(string? text) => text?.Length > MaxText ? text.Substring(0, MaxText) : text;

    private static void Returned(string name, string family, Scope scope, nint result, nint subject, bool? past = null) {
        try {
            if (!Sample(name, 512)) return;
            var output = Read(result);
            Write(family, new { name, scope.call, scope.outer, subject = Token(subject), past,
                result = Clip(output), truncated = output?.Length > MaxText });
        } catch (Exception ex) { Error(name, ex); }
    }

    private static void Effect(string name, Scope scope, nint self, nint card, bool? deals = null, int? amount = null,
                               int? damageType = null, int? deckType = null) {
        try {
            if (!Sample(name, 1536)) return;
            var label = Il2CppObjectPool.Get<EffectView>(self)?.TooltipLabel;
            string text = "";
            var status = label == null ? "unbound" :
                label.GetComponentInParent<TMP_InputField>(true) != null ? "protected" :
                Plugin.TryReadStringLabel(label, out text) ? "bound-snapshot" : "no-safe-string";
            Write("effect", new { name, scope.call, scope.outer, card = Token(card), effect = Token(self),
                label = Token(label?.Pointer ?? IntPtr.Zero), status, deals, amount, damageType, deckType,
                result = status == "bound-snapshot" ? Clip(text) : null, truncated = text?.Length > MaxText });
        } catch (Exception ex) { Error(name, ex); }
    }

    private static int? Token(nint address) {
        if (address == 0) return null;
        lock (Gate) {
            if (Ids.TryGetValue(address, out var value)) return value;
            if (Ids.Count >= 16384) {
                if (Errors.Add("identity")) Write("limit", new { channel = "identity", limit = 16384 });
                return null;
            }
            Ids.Add(address, value = Ids.Count + 1);
            return value;
        }
    }

    // Only coalesce successive identical refreshes of the temporary description.
    // Never suppress a setter, another label, a visibility transition or a long value.
    private static readonly Dictionary<nint,(string text, bool active)> Descriptions = new();
    private static long repeatedDescriptions;
    private static bool RepeatDescription(nint label, string source, string? applied, string outcome, bool active) {
        lock (Gate) {
            if (outcome != "unchanged" || source.Length > MaxText || (applied != null && applied != source)) {
                Descriptions.Remove(label);
                return false;
            }
            if (Descriptions.TryGetValue(label, out var last) && last == (source, active)) {
                if (++repeatedDescriptions == 1 || repeatedDescriptions % 2048 == 0)
                    Write("coalesced", new { channel = "temporary-description", skipped = repeatedDescriptions });
                return true;
            }
            if (Descriptions.Count < 64 || Descriptions.ContainsKey(label)) Descriptions[label] = (source, active);
            return false;
        }
    }

    private static bool Sample(string channel, int limit) {
        lock (Gate) {
            Counts.TryGetValue(channel, out long n);
            Counts[channel] = ++n;
            if (n <= limit) return true;
            if (n == limit + 1 || n % 2048 == 0) Write("limit", new { channel, limit, observed = n });
            return false;
        }
    }

    private static void Write(string kind, object data) {
        lock (Gate) {
            Diagnostics.Info("NATIVE_TEXT " + JsonSerializer.Serialize(new {
                session = Session, seq = ++sequence, ms = Environment.TickCount64, kind, data
            }));
        }
    }

    private static void Error(string channel, Exception ex) {
        try {
            lock (Gate) {
                if (Errors.Add(channel)) Write("error", new { channel, error = ex.GetType().Name, message = ex.Message });
            }
        } catch { /* A failed logger must not interrupt the game. */ }
    }

    private static bool HasText(string source) {
        bool tag = false;
        foreach (char c in source) {
            if (c == '<') tag = true;
            else if (c == '>') tag = false;
            else if (!tag && char.IsLetter(c)) return true;
        }
        return false;
    }

    internal static void Display(TMP_Text label, string? source, string? applied, string outcome, CardView? builderOwner = null) {
        if (!enabled || string.IsNullOrEmpty(source)) return;
        try {
            var name = label.gameObject.name;
            if (name is not ("Body Label" or "Advanced Label" or "Setup Label" or "Hint Label" or "Tooltip Label"
                or "Message Label" or "Heading Label" or "Info Label" or "Description Label" or "Tooltip Text")
                && !SurfaceProbe.IsEffectTooltip(label)) return;
            if (!HasText(source) || label.GetComponentInParent<TMP_InputField>(true) != null) return;
            var path = SurfaceProbe.PathOf(label);
            if (path.Length == 0) return;
            var view = builderOwner;
            string channel;
            if (name is "Body Label" or "Setup Label" or "Advanced Label") {
                view ??= label.GetComponentInParent<CardView>(true);
                if (view == null || !(label == view.BodyLabel || label == view.SetupLabel || label == view.AdvancedLabel)) return;
                channel = "body-label";
            } else if (path == SurfaceProbeRules.HintPath) channel = "hint-label";
            else if (SurfaceProbe.IsEffectTooltip(label)) channel = "effect-label";
            else if (name is "Message Label" or "Heading Label" or "Info Label" or "Description Label" or "Tooltip Label") channel = "result-label";
            else return;
            var active = label.gameObject.activeInHierarchy;
            bool temporary = channel == "result-label" && path == "Canvas/Temporary Full Card Panel/Description Label";
            if (temporary && RepeatDescription(label.Pointer, source, applied, outcome, active)) return;
            if (!Sample(temporary ? "temporary-description" : channel, channel == "body-label" ? 8192 : 2048)) return;
            var card = view?.Card;
            Write(channel, new { path, card = Token(card?.Pointer ?? IntPtr.Zero), cardId = card?.Card?.CardDefinition?.Identifier,
                label = Token(label.Pointer), active, route = builderOwner == null ? "pre-render" : "builder",
                source = Clip(source), display = Clip(applied ?? source), outcome,
                truncated = source.Length > MaxText || applied?.Length > MaxText });
        } catch (Exception ex) { Error("display", ex); }
    }
}
#endif
