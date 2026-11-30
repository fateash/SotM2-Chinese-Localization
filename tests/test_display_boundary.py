"""Architecture guards for the native-first display boundary; not an engine simulation."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[1]
class NativeDisplayBoundaryTests(unittest.TestCase):
    def test_no_engine_text_replacement_calls_or_input_hook(self):
        runtime = ROOT / "runtime"
        source = "\n".join(p.read_text() for p in runtime.glob("*.cs"))
        self.assertNotIn("PerformReplacementsOnGameText", source)
        probe = (runtime / "NativeTextProbe.cs").read_text()
        self.assertTrue(probe.startswith("#if SOTM_DIAGNOSTICS\n") and probe.rstrip().endswith("#endif"))
        self.assertEqual(source.count("ReplaceTemplatesAndInsertSpecifics"), 1)
        self.assertIn('typeof(TextHelper), "ReplaceTemplatesAndInsertSpecifics"', probe)
        self.assertIn("harmony.Patch(target, postfix:", probe)
        for forbidden in ("prefix:", "transpiler:", ".Invoke(", "ref string", "out string", "__result =", ".text="):
            self.assertNotIn(forbidden, probe)
        self.assertNotIn("CardPrefix", source)
    def test_rendered_transform_has_no_engine_or_unity_dependencies(self):
        source = (ROOT / "runtime/RenderedDisplayRules.cs").read_text()
        self.assertNotIn("Handelabra", source)
        self.assertNotIn("UnityEngine", source)
        self.assertNotIn("CardController", source)
