import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import tempfile
import unittest

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('compatibility',ROOT/'tools/check_build_compatibility.py')
compat=importlib.util.module_from_spec(spec);spec.loader.exec_module(compat)

class CompatibilityTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.root=Path(self.tmp.name)
        for n in ['release/runtime-lock.json','release/build-compatibility.json','runtime/CardBuilderNativeInput.cs','runtime/Plugin.cs']:
            p=self.root/n;p.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/n,p)
    def test_current_source_contract(self):
        self.assertEqual(compat.check(self.root)['sourceConsistency'],'pass')
    def test_build_drift_rejected(self):
        p=self.root/'release/runtime-lock.json';d=json.loads(p.read_text());d['buildId']='different';p.write_text(json.dumps(d))
        with self.assertRaisesRegex(ValueError,'build differs'):compat.check(self.root)
    def test_inactive_ancestor_regression_rejected(self):
        p=self.root/'runtime/Plugin.cs';p.write_text(p.read_text().replace('GetComponentInParent<CardView>(true)','GetComponentInParent<CardView>()'))
        with self.assertRaisesRegex(ValueError,'Inactive card'):compat.check(self.root)
    def test_self_consistent_package_with_stale_guard_rejected(self):
        p=self.root/'release/runtime-lock.json';d=json.loads(p.read_text());rel='BepInEx/core/BepInEx.Unity.IL2CPP.dll'
        binary=b'self consistent package, but obsolete embedded guard'
        dll=self.root/rel;dll.parent.mkdir(parents=True);dll.write_bytes(binary)
        d['files'][rel]=hashlib.sha256(binary).hexdigest();p.write_text(json.dumps(d))
        with self.assertRaisesRegex(ValueError,'Embedded loader guard'):compat.check(self.root,runtime=self.root)
    def test_native_rva_drift_rejected(self):
        p=self.root/'runtime/CardBuilderNativeInput.cs';p.write_text(p.read_text().replace('0x25c34e0','0x25c34e1'))
        with self.assertRaisesRegex(ValueError,'native RVA'):compat.check(self.root)
    def test_wrong_game_rejected(self):
        p=self.root/'wrong.dll';p.write_bytes(b'wrong game')
        with self.assertRaisesRegex(ValueError,'Wrong game'):compat.check(self.root,game_assembly=p)
