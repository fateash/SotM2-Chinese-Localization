from collections import Counter
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
PWSH = os.environ.get('SOTM2_PWSH') or shutil.which('pwsh')


class NativeTextTests(unittest.TestCase):
    def test_pinned_entry_points(self):
        table = json.loads((ROOT / 'probe/native-text-27076461.json').read_text())
        lock = json.loads((ROOT / 'release/runtime-lock.json').read_text())
        self.assertEqual(table['files'], lock['gameFiles'])
        self.assertEqual(table['buildId'], lock['buildId'])
        entries = table['entries']
        self.assertEqual(Counter(e['family'] for e in entries), dict(hint=13, body=1, effect=5, damage=2, friendly=2))
        self.assertEqual(len(set(e['rva'] for e in entries)), 23)
        self.assertEqual(len(set(e['name'] for e in entries)), 23)
        for entry in entries:
            self.assertNotEqual(entry['name'], 'ActivationView.GetHintText')
            self.assertEqual(len(bytes.fromhex(entry['prologue'])), 16)
        probe = (ROOT/'runtime/NativeTextProbe.cs').read_text()
        self.assertTrue(probe.startswith('#if SOTM_DIAGNOSTICS\n') and probe.rstrip().endswith('#endif'))
        self.assertNotIn('.text=', probe)
        self.assertNotIn('.text;', probe)

    @unittest.skipUnless(PWSH, 'PowerShell required')
    def test_link_scopes(self):
        events = []

        def add(kind, ms=100, **data):
            seq = len(events) + 1
            events.append(dict(kind=kind, ms=ms, seq=seq, session='test', data=data))
            return seq

        def label(kind, source, **args):
            return add(kind, source=source, route='builder' if kind=='body-label' else 'pre-render', outcome='unchanged',
                       **dict(dict(card=None, label=3, truncated=False), **args))

        def produce(kind, result, **args):
            return add(kind, name=kind, result=result, **dict(dict(call=len(events)+1, outer=0, truncated=False), **args))

        add('setup', version='0.1.55-diag.1', build='27076461')
        for kind in ('hint','body','effect','damage','friendly'):
            add('hook', name=kind, family=kind, status='installed')
        produce('hint', 'Choose one.')
        exact = label('hint-label', '<b>Ra:</b> Choose one.')
        produce('hint', 'Choose one.')
        repeated = label('hint-label', 'Choose one.')
        case = label('hint-label', 'CHOOSE ONE.')
        sub = label('hint-label', 'Choose one. More instructions.')
        produce('body', 'A body.', card=7)
        card = label('body-label', 'Heading\r\nA body.\r\n', card=7)
        wrong = label('body-label', 'A body.', card=8)
        unknown = label('body-label', 'A body.')
        clipped = label('body-label', 'A body.', card=7, truncated=True)
        damage = produce('damage', 'A dealt 2 damage.', outer=500)
        friendly = produce('friendly', 'Modified.', call=500)
        message = label('result-label', 'Modified.')
        produce('effect', 'Immune.', label=3, status='bound-snapshot')
        old = label('body-label', 'A body.', card=7, ms=3101)
        hover = label('effect-label', 'Immune.', ms=5000)
        produce('effect', 'Changed.', label=3, status='bound-snapshot', ms=5100)
        recycled = label('effect-label', 'Immune.', ms=5200)
        power = '<style=PowerHeading>POWER: </style><style=PowerBody>X <b>(0)</b>.\r\n</style>'
        a = produce('body', 'A.', card=7)
        b = produce('body', 'X <b>(0)</b>.', card=7)
        combined = label('body-label', 'A.\r\n'+power, card=7)
        for change, text in [({'card':8}, power), ({'card':7,'truncated':True}, power),
                             ({'card':7}, power.replace('(0)', '(3)')), ({'card':7}, power+'extra')]:
            produce('body','X <b>(0)</b>.', **change)
            label('body-label',text,card=7)
        produce('body','X <b>(0)</b>.',card=7)
        label('body-label',power,card=7,ms=201)
        produce('body','X <b>(0)</b>.',card=7)
        add('coalesced', skipped=1)
        label('body-label',power,card=7)
        leftname='UsePowerActivationView.GetHintText'
        rightname='PhaseTriggerActivationView.GetHintText'
        left='Click a power to use it.'
        right='Click a card to activate its <nobr><sprite name="PowerPhase"> <b>POWER PHASE</b></nobr> effect.'
        for name in (leftname,rightname):
            add('hook',name=name,family='hint',status='installed')
        l=add('hint',name=leftname,result=left,call=600,outer=0,truncated=False)
        label('hint-label',left+' '+right)
        r=add('hint',name=rightname,result=right,call=601,outer=0,truncated=False)
        compound=label('hint-label',left+' '+right)
        label('hint-label',left+' '+right+' extra')
        label('hint-label',left+' '+right,ms=201)
        h='<style=AbilityHeading><sprite name="Perform"> PERFORM</style>\r\n'
        c=produce('body','Apply.',card=9)
        struck=label('body-label','<s>'+h+'Apply.\r\n</s>',card=9)
        produce('body','Apply.',card=9)
        label('body-label','<s>'+h+'Apply.\r\n',card=9)
        heading='<voffset=-0.3em><space=-1em><sprite name="DrawPhase"><space=.5em><style=DrawPhase>DRAW PHASE</style></voffset>\r\n'
        draw=produce('body','Draw 1 card.',card=10)
        drawn=label('body-label',heading+'Draw 1 card.\r\n',card=10)
        produce('body','Draw 1 card.',card=10)
        label('body-label',heading+'Draw 2 cards.\r\n',card=10)
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp)
            (p/'log').write_text(''.join('NATIVE_TEXT ' + json.dumps(e) + '\n' for e in events))
            script = p/'run.ps1'
            script.write_text("param($helper,$src,$outPath)\nSet-StrictMode -Version 2\n"
                              "$ErrorActionPreference='Stop'\n. $helper\nExport-NativeTextEvidence $src $outPath\n")
            subprocess.run([PWSH, '-NoProfile', '-File', str(script), str(ROOT/'probe/Native-Text-Evidence.ps1'),
                            str(p/'log'), str(p/'report')], check=True)
            report = json.loads((p/'report').read_text())
        rows = {r['displaySeq']: r for r in report['displayLinks']}
        self.assertEqual(report['damagedOrMissingRecords'], 0)
        self.assertEqual(report['adjacentBodyCandidates'], [
            dict(displaySeq=combined,producerSeqs=[a,b],elapsedMs=0),
            dict(displaySeq=struck,producerSeqs=[c],elapsedMs=0),
            dict(displaySeq=drawn,producerSeqs=[draw],elapsedMs=0)])
        self.assertEqual(report['combinedHintCandidates'], [dict(displaySeq=compound,powerSeqs=[l],phaseSeqs=[r])])
        self.assertEqual(report['nestedCalls'], [dict(parentSeq=friendly, childSeq=damage)])
        self.assertEqual(rows[exact]['links'][0]['relation'], 'named-hint')
        self.assertEqual(rows[repeated]['status'], 'ambiguous')
        self.assertEqual(rows[repeated]['links'][0]['candidateCount'], 2)
        self.assertEqual(rows[message]['links'][0]['producerSeqs'], [friendly])
        self.assertEqual(rows[card]['links'][0]['relation'], 'whole-line')
        self.assertEqual(rows[hover]['status'], 'candidate')
        self.assertEqual(rows[clipped]['status'], 'truncated')
        for seq in (case, sub, wrong, unknown, old, recycled):
            self.assertEqual(rows[seq]['status'], 'unpaired')
