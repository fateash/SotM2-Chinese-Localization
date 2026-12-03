"""Independently check build pins, embedded runtime guards and native PE entry bytes.

Run with the exact game assembly and runtime before packaging. No game execution.
The separate runtime-guard-check executes the actual loader predicate.
"""
import argparse
import hashlib
import json
from pathlib import Path
import struct

ROOT = Path(__file__).resolve().parents[1]

def require(condition, message):
    if not condition:
        raise ValueError(message)

def pe_bytes(data, rva, size):
    require(data[:2] == b'MZ', 'Not a PE file')
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    require(data[pe:pe+4] == b'PE\0\0', 'Invalid PE signature')
    machine, sections = struct.unpack_from('<HH', data, pe+4)
    require(machine == 0x8664, 'Expected x64 game assembly')
    opt_size = struct.unpack_from('<H', data, pe+20)[0]
    for i in range(sections):
        section = pe+24+opt_size+40*i
        virtual_size, address, raw_size, raw = struct.unpack_from('<IIII', data, section+8)
        if address <= rva and rva+size <= address+raw_size:
            offset = raw+rva-address
            require(offset+size <= len(data), 'PE range exceeds file')
            return data[offset:offset+size]
    raise ValueError('Native entry outside file-backed sections')

def check(root=ROOT, runtime=None, game_assembly=None):
    lock = json.loads((root/'release/runtime-lock.json').read_text())
    compatibility = json.loads((root/'release/build-compatibility.json').read_text())
    require(lock['buildId'] == compatibility['buildId'], 'Compatibility build differs from runtime lock')
    hook = compatibility['cardTextHook']
    code = (root/hook['source']).read_text()
    for value in lock['gameFiles'].values():
        require(value.lower() in code.lower(), 'Plugin game guard differs from runtime lock')
    require(hook['rva'].lower() in code.lower(), 'Plugin native RVA differs')
    require(hook['prologue'].lower() in code.lower(), 'Plugin native prologue differs')
    plugin = (root/'runtime/Plugin.cs').read_text()
    require('GetComponentInParent<CardView>(true)' in plugin, 'Inactive card owner lookup missing')
    require('GetComponentInParent<TMP_InputField>(true)' in plugin, 'Inactive input protection missing')
    require('class CardViewUpdateBodyTextHook' not in plugin, 'Unverified Nullable ABI hook restored')
    require(hook['nativeArguments'] == ['pointer','pointer','int32','int32','pointer'], 'Native ABI requires renewed review')
    if runtime is not None:
        for key in ('loaderGuard','fieldHook'):
            entry = compatibility[key]
            data = (runtime/entry['file']).read_bytes()
            require(hashlib.sha256(data).hexdigest() == lock['files'][entry['file']], 'Runtime hash mismatch: '+entry['file'])
            if key == 'loaderGuard':
                for value in lock['gameFiles'].values():
                    require(value.upper().encode('utf-16le') in data, 'Embedded loader guard still targets another build')
                require(('BUILD_GUARD_OK '+lock['buildId']).encode('utf-16le') in data, 'Loader build marker mismatch')
            else:
                require(('RVA='+entry['rva'].upper().replace('0X','0x')).encode('utf-16le') in data, 'Embedded field-hook marker mismatch')
    if game_assembly is not None:
        data = game_assembly.read_bytes()
        require(hashlib.sha256(data).hexdigest() == lock['gameFiles']['GameAssembly.dll'], 'Wrong game assembly')
        for key in ('fieldHook','cardTextHook'):
            entry = compatibility[key]; expected = bytes.fromhex(entry['prologue'])
            require(pe_bytes(data,int(entry['rva'],16),len(expected)) == expected, 'Native entry prologue mismatch: '+key)
    return {'buildId':lock['buildId'], 'sourceConsistency':'pass', 'embeddedRuntimePins':'pass' if runtime else 'not-run',
            'nativePeEntries':'pass' if game_assembly else 'not-run', 'windowsLiveExecution':'not-performed'}

if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('--runtime',type=Path)
    p.add_argument('--game-assembly',type=Path)
    a = p.parse_args()
    print(json.dumps(check(runtime=a.runtime,game_assembly=a.game_assembly)))
