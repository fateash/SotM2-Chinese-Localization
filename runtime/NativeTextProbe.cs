#if SOTM_DIAGNOSTICS
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using BepInEx;
using Handelabra.Sentinels2.Engine.Controller;
using Handelabra.Sentinels2.View;
using HarmonyLib;
using TMPro;

namespace SotM2Chinese;

// Observation is limited to normal returns from three distinct native implementations.
// Sessions, clock values and object tokens have no meaning across game processes.
internal static class NativeTextProbe {
    private const string AssemblyHash = "f7d7ca3479310c4e09c90849a6d65c78fdc2cf3a648fbd6bf51c48601e6ed7ee";
    private const string MetadataHash = "b252acf9da519ce15729a43eb6b2cf6d643fda3200b2fdc7a146476819c05969";
    private const int TextLimit = 3072;
    private static readonly object Gate = new();
    private static readonly string Session = Guid.NewGuid().ToString("N");
    private static readonly Dictionary<IntPtr, int> Tokens = new();
    private static readonly Dictionary<string, long> Counts = new();
    private static readonly HashSet<string> Errors = new();
    private static long sequence;
    private static bool enabled;

    private static bool Matches(string relative, string expected) {
        using var stream = File.OpenRead(Path.Combine(Paths.GameRootPath, relative));
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    internal static void Install(Harmony harmony) {
        try {
            if (!Matches("GameAssembly.dll", AssemblyHash) ||
                !Matches("Sentinels2_Data/il2cpp_data/Metadata/global-metadata.dat", MetadataHash)) {
                Write("setup", new { status = "build-mismatch" });
                return;
            }
            enabled = true;
            Write("setup", new { status = "build-verified", version = "0.1.51-diag.2" });
            var activation = new[] { typeof(Activation) };
            Hook(harmony, typeof(SelectCardActivationView), "GetHintText", activation, false, nameof(SelectReturned));
            Hook(harmony, typeof(WouldBeDealtDamageTriggerActivationView), "GetHintText", activation, false, nameof(DamageReturned));
            Hook(harmony, typeof(TextHelper), "ReplaceTemplatesAndInsertSpecifics",
                new[] { typeof(CardController), typeof(GameTextController), typeof(string), typeof(bool),
                    typeof(string), typeof(bool), typeof(bool), typeof(bool) }, true, nameof(BodyReturned));
        } catch (Exception e) { Error("setup", e); }
    }

    private static void Hook(Harmony harmony, Type type, string name, Type[] args, bool isStatic, string observer) {
        string method = type.FullName + "." + name;
        try {
            var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic |
                (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var target = type.GetMethod(name, flags, null, args, null);
            if (type.Assembly.GetName().Name != "Sentinels2" || target?.ReturnType != typeof(string))
                throw new MissingMethodException(method);
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(NativeTextProbe), observer));
            Write("hook", new { method, status = "installed" });
        } catch (Exception e) { Write("hook", new { method, status = "failed", error = e.GetType().Name, message = e.Message }); }
    }

    private static void Write(string kind, object data) {
        lock (Gate) {
            Diagnostics.Info("NATIVE_TEXT " + JsonSerializer.Serialize(new {
                session = Session, seq = ++sequence, ms = Environment.TickCount64, kind, data
            }));
        }
    }

    private static void Error(string channel, Exception e) {
        lock (Gate) {
            if (Errors.Add(channel)) Write("error", new { channel, error = e.GetType().Name, message = e.Message });
        }
    }

    // Called under Gate. Keep a bounded per-session map without retaining game objects.
    private static int? Token(IntPtr pointer) {
        if (pointer == IntPtr.Zero) return null;
        if (Tokens.TryGetValue(pointer, out int token)) return token;
        if (Tokens.Count >= 8192) return null;
        Tokens[pointer] = token = 1 + Tokens.Count;
        return token;
    }

    private static bool Sample(string channel, int limit) {
        Counts.TryGetValue(channel, out long n);
        Counts[channel] = ++n;
        if (n <= limit) return true;
        if (n == limit + 1 || n % 2048 == 0) Write("limit", new { channel, limit, observed = n });
        return false;
    }

    private static string? Clip(string? value) =>
        value?.Length > TextLimit ? value.Substring(0, TextLimit) : value;

    public static void SelectReturned(Activation __0, string __result) =>
        Hint("select", __0, __result);

    public static void DamageReturned(Activation __0, string __result) =>
        Hint("damage", __0, __result);

    private static void Hint(string channel, Activation activation, string? result) {
        try {
            lock (Gate) {
                if (Sample(channel, 1024)) Write(channel, new { activation = Token(activation?.Pointer ?? IntPtr.Zero),
                    result = Clip(result), truncated = result?.Length > TextLimit });
            }
        } catch (Exception e) { Error(channel, e); }
    }

    // __2 is the immutable by-value input from this very call, available alongside its return.
    public static void BodyReturned(CardController __0, string __2, bool __3, string __4, bool __5, bool __6, bool __7, string __result) {
        try {
            lock (Gate) {
                if (Sample("body", 4096)) Write("body", new { card = Token(__0?.Pointer ?? IntPtr.Zero),
                    template = Clip(__2), result = Clip(__result), resolveH = __3, hexColor = Clip(__4), ignoreH = __5,
                    removeDiacritics = __6, useWhiteH = __7, truncated = __2?.Length > TextLimit || __4?.Length > TextLimit || __result?.Length > TextLimit });
            }
        } catch (Exception e) { Error("body", e); }
    }

    private static bool HasVisibleLetter(string text) {
        bool inTag = false;
        foreach (char ch in text) {
            if (ch == '<') inTag = true;
            else if (ch == '>') inTag = false;
            else if (!inTag && char.IsLetter(ch)) return true;
        }
        return false;
    }

    internal static void Render(TMP_Text label, string? source, string? applied, string outcome) {
        if (!enabled || string.IsNullOrWhiteSpace(source)) return;
        try {
            string name = label.gameObject.name;
            bool hint = name == "Hint Label";
            if (!hint && name is not ("Body Label" or "Setup Label" or "Advanced Label")) return;
            if (!HasVisibleLetter(source)) return;
            var view = hint ? null : label.GetComponentInParent<CardView>();
            if (!hint && view == null) return;
            var nodes = new Stack<string>();
            for (var node = label.transform; node != null; node = node.parent) {
                if (nodes.Count == 32) return;
                nodes.Push(node.name);
            }
            string path = string.Join("/", nodes);
            if (hint && path != SurfaceProbeRules.HintPath) return;
            string channel = hint ? "hint-label" : "body-label";
            lock (Gate) {
                if (!Sample(channel, hint ? 2048 : 4096)) return;
                var card = view?.Card;
                Write(channel, new { path, card = Token(card?.Pointer ?? IntPtr.Zero), cardId = card?.Card?.CardDefinition?.Identifier,
                    source = Clip(source), display = Clip(applied ?? source), outcome,
                    truncated = source.Length > TextLimit || applied?.Length > TextLimit });
            }
        } catch (Exception e) { Error("render", e); }
    }
}
#endif
