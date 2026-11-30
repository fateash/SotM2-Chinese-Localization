"""Build an internal diagnostic kit from the exact published player archive."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = '0.1.51-diag.2'
PLAYER_SHA256 = '0ea6d081382523165f0d026031fee8b9f710d0f81f2483c0c0b43b9764ef91c7'
PLUGIN = 'BepInEx/plugins/SotM2ChinesePrototype/'

def sha(data):
    return hashlib.sha256(data).hexdigest()

def build(player_zip, dll, catalog, out, commit):
    if sha(player_zip.read_bytes()) != PLAYER_SHA256:
        raise ValueError('Expected the exact published 0.1.51 player ZIP')
    binary = dll.read_bytes()
    if b'internal-diagnostics' not in binary or b'player-no-diagnostics' in binary:
        raise ValueError('An independently built diagnostic DLL is required')
    for marker in ('SURFACE_PROBE ', 'SURFACE_PROBE_ENABLED', 'NATIVE_TEXT ', '0.1.51-diag.2', 'PROTOTYPE_LOADED 0.1.51'):
        if marker.encode('utf-16le') not in binary:
            raise ValueError('Diagnostic marker missing: ' + marker)
    package = out / ('SotM2-Chinese-Diagnostic-' + VERSION)
    payload = package / 'payload'
    with zipfile.ZipFile(player_zip) as z:
        prefix = 'SotM2-Chinese-Player-0.1.51/'
        baseline = json.loads(z.read(prefix + 'manifest.json'))
        for name, expected in baseline['files'].items():
            if sha(z.read(prefix + 'payload/' + name)) != expected:
                raise ValueError('Player manifest mismatch: ' + name)
        config = (ROOT / 'probe/dynamic-pilot.json').read_bytes()
        compiled = catalog.read_bytes()
        candidate = json.loads(compiled)
        if candidate.get('SchemaVersion') != 2 or candidate.get('BuildId') != baseline['buildId']:
            raise ValueError('Candidate catalog build/schema mismatch')
        payload.mkdir(parents=True, exist_ok=False)
        for path in baseline['files']:
            if path.startswith(PLUGIN):
                name = path[len(PLUGIN):]
                if name in ('SotM2ChinesePrototype.dll', 'display-rules.json', 'sample-texts.json'):
                    continue
                if '/' in name:
                    raise ValueError('Unexpected nested plugin file')
                (payload / name).write_bytes(z.read(prefix + 'payload/' + path))
        (payload / 'sample-texts.json').write_bytes(compiled)
        (payload / 'surface-probe.json').write_bytes(config)
        (payload / 'SotM2ChinesePrototype.dll').write_bytes(binary)
        (payload / 'sotm2.zh.prototype.cfg').write_bytes(z.read(prefix + 'payload/BepInEx/config/sotm2.zh.prototype.cfg'))
    for name in ('Manage-Names.ps1', 'Diagnostic-Logging.ps1', 'Native-Text-Evidence.ps1'):
        shutil.copy2(ROOT / 'probe' / name, package / ('Manage.ps1' if name == 'Manage-Names.ps1' else name))
    shutil.copy2(ROOT / 'docs/DIAGNOSTIC-0.1.51-diag.2.md', package / '使用说明.md')
    names = sorted(p.name for p in payload.iterdir() if p.suffix != '.cfg')
    required = ('BepInEx/core/BepInEx.Unity.IL2CPP.dll', 'BepInEx/core/Il2CppInterop.Runtime.dll',
                'BepInEx/interop/Sentinels2.dll', 'BepInEx/interop/Sentinels2Engine.dll', 'BepInEx/interop/Unity.TextMeshPro.dll')
    manifest = dict(version=VERSION, pluginVersion='0.1.51', buildId=baseline['buildId'],
        flavor='internal-diagnostics', diagnosticLogging=True, liveStatus='pending-user-test',
        sourceCommit=commit, baseline='v0.1.51', baselineZipSha256=PLAYER_SHA256,
        baselineSourceCommit=baseline['sourceCommit'], gameFiles=baseline['gameFiles'],
        runtimeFiles={n: baseline['files'][n] for n in required},
        pluginFiles={n: sha((payload / n).read_bytes()) for n in names},
        dllSha256=sha(binary), probeSha256=sha(config),
        configSha256=sha((payload / 'sotm2.zh.prototype.cfg').read_bytes()),
        installationMode='clean-project-payload-existing-player-runtime',
        heroArtKeys=sorted(r['kind'] + '/' + r['sprite'] for r in json.loads((ROOT / 'art/hero-art/manifest.json').read_text())['entries']),
        installerSha256=sha((package / 'Manage.ps1').read_bytes()),
        nativeTextHelperSha256=sha((package / 'Native-Text-Evidence.ps1').read_bytes()),
        loggingHelperSha256=sha((package / 'Diagnostic-Logging.ps1').read_bytes()))
    (package / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')
    for filename, action in [('01-Clean-And-Install.cmd', 'CleanInstall'), ('02-Verify-Clean-State.cmd', 'Verify'),
                             ('03-Collect-Evidence.cmd', 'Collect'), ('04-Restore-Previous.cmd', 'Restore')]:
        (package / filename).write_bytes(('@echo off\r\npowershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Manage.ps1" -Action ' + action + '\r\nset "rc=%errorlevel%"\r\npause\r\nexit /b %rc%\r\n').encode('ascii'))
    archive = out / (package.name + '.zip')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for p in sorted(package.rglob('*')):
            if p.is_file():
                z.write(p, p.relative_to(out))
    with zipfile.ZipFile(archive) as z:
        if z.testzip():
            raise ValueError('Archive corruption')
        for name, expected in manifest['pluginFiles'].items():
            if sha(z.read(package.name + '/payload/' + name)) != expected:
                raise ValueError('Archived payload mismatch: ' + name)
    return archive

if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    for name in ('player-zip', 'dll', 'catalog', 'out'):
        parser.add_argument('--' + name, type=Path, required=True)
    parser.add_argument('--source-commit', required=True)
    args = parser.parse_args()
    print(build(args.player_zip, args.dll, args.catalog, args.out, args.source_commit))
