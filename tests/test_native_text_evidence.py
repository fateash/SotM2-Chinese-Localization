import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
PWSH = os.environ.get('SOTM2_PWSH') or shutil.which('pwsh')


@unittest.skipUnless(PWSH, 'PowerShell required')
class NativeTextEvidenceTests(unittest.TestCase):
    def test_matching_scope_time_and_ambiguity(self):
        events = []

        def add(kind, ms=100, **data):
            seq = len(events) + 1
            events.append(dict(kind=kind, ms=ms, seq=seq, session='test', data=data))
            return seq

        def label(kind, source, **args):
            return add(kind, source=source, outcome='unchanged', **dict(dict(card=None, truncated=False), **args))

        add('setup', status='build-verified')
        add('select', result='Choose one.', truncated=False)
        exact = label('hint-label', '<b>Ra:</b> Choose one.')
        add('damage', result='Choose one.', truncated=False)
        repeated = label('hint-label', 'Choose one.')
        case = label('hint-label', 'CHOOSE ONE.')
        sub = label('hint-label', 'Choose one. More instructions.')
        add('body', card=7, result='A body.', template='{X}', truncated=False)
        card = label('body-label', 'Heading\nA body.', card=7)
        wrong = label('body-label', 'A body.', card=8)
        unknown = label('body-label', 'A body.')
        clipped = label('body-label', 'A body.', card=7, truncated=True)
        old = label('body-label', 'A body.', card=7, ms=3101)
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp)
            (p / 'log').write_text(''.join('NATIVE_TEXT ' + json.dumps(e) + '\n' for e in events))
            script = p / 'run.ps1'
            script.write_text("param($helper,$src,$outPath)\nSet-StrictMode -Version 2\n"
                              "$ErrorActionPreference='Stop'\n. $helper\nExport-NativeTextEvidence $src $outPath\n")
            subprocess.run([PWSH, '-NoProfile', '-File', str(script), str(ROOT/'probe/Native-Text-Evidence.ps1'),
                            str(p/'log'), str(p/'report')], check=True)
            report = json.loads((p/'report').read_text())
        rows = {r['displaySeq']: r for r in report['displayLinks']}
        self.assertEqual(report['damagedOrMissingRecords'], 0)
        self.assertEqual(rows[exact]['links'][0]['relation'], 'named-hint')
        self.assertEqual(rows[repeated]['status'], 'ambiguous')
        self.assertEqual(rows[repeated]['links'][0]['candidateCount'], 2)
        self.assertEqual(rows[card]['links'][0]['relation'], 'whole-line')
        self.assertEqual(rows[clipped]['status'], 'truncated')
        for seq in (case, sub, wrong, unknown, old):
            self.assertEqual(rows[seq]['status'], 'unpaired')
