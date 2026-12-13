"""Build an internal diagnostic kit from the exact published player archive."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = '0.1.54-diag.4'
PLAYER_VERSION = '0.1.54'
PLUGIN = 'BepInEx/plugins/SotM2ChinesePrototype/'

def sha(data):
    return hashlib.sha256(data).hexdigest()

def build(player_zip, dll, catalog, out, commit, expected_player_sha256):
    if sha(player_zip.read_bytes()) != expected_player_sha256:
        raise ValueError('Expected the exact verified 0.1.54 player ZIP')
    binary = dll.read_bytes()
    if b'internal-diagnostics' not in binary or b'player-no-diagnostics' in binary:
        raise ValueError('An independently built diagnostic DLL is required')
    for marker in ('SURFACE_PROBE ', 'SURFACE_PROBE_ENABLED', 'NATIVE_TEXT ', VERSION, 'PROTOTYPE_LOADED 0.1.54'):
        if marker.encode('utf-16le') not in binary:
            raise ValueError('Diagnostic marker missing: ' + marker)
    entries = (ROOT / 'probe/native-text-27076461.json').read_bytes()
    if entries not in binary or len(json.loads(entries)['entries']) != 23:
        raise ValueError('Missing or stale native text binding table')
    package = out / ('SotM2-Chinese-Diagnostic-' + VERSION)
    payload = package / 'payload'
    with zipfile.ZipFile(player_zip) as z:
        prefix = 'SotM2-Chinese-Player-' + PLAYER_VERSION + '/'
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
    shutil.copy2(ROOT / 'docs/DIAGNOSTIC-0.1.54-diag.4.md', package / '使用说明.md')
    names = sorted(p.name for p in payload.iterdir() if p.suffix != '.cfg')
    required = ('BepInEx/core/BepInEx.Unity.IL2CPP.dll', 'BepInEx/core/Il2CppInterop.Runtime.dll',
                'BepInEx/interop/Sentinels2.dll', 'BepInEx/interop/Sentinels2Engine.dll', 'BepInEx/interop/Unity.TextMeshPro.dll')
    manifest = dict(version=VERSION, pluginVersion=PLAYER_VERSION, buildId=baseline['buildId'],
        flavor='internal-diagnostics', diagnosticLogging=True, liveStatus='pending-user-test',
        sourceCommit=commit, baseline='v'+PLAYER_VERSION, baselineZipSha256=expected_player_sha256,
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
    # Include the complete matching player installer as a separate bootstrap step.
    with zipfile.ZipFile(player_zip) as player:
        for name in player.namelist():
            if not name.startswith(prefix) or name.endswith('/'):
                continue
            rel=name[len(prefix):]
            if '..' in Path(rel).parts:raise ValueError('Unsafe player path')
            target=package/'BasePlayer'/rel;target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(player.read(name))
    (package/'00-Install-or-Update-Base.cmd').write_bytes(b'@echo off\r\ncall "%~dp0BasePlayer\\01-Install-or-Update.cmd"\r\n')
    # Share byte-identical content with the complete bootstrap; keep diagnostic DLL separate.
    sources = {}
    for item in sorted(payload.iterdir()):
        rel = PLUGIN + item.name
        if item.name == 'surface-probe.json':
            rel = PLUGIN + 'display-rules.json'
        elif item.name == 'sotm2.zh.prototype.cfg':
            rel = 'BepInEx/config/sotm2.zh.prototype.cfg'
        shared = package / 'BasePlayer/payload' / rel
        if item.name != 'SotM2ChinesePrototype.dll' and shared.is_file() and sha(item.read_bytes()) == sha(shared.read_bytes()):
            sources[item.name] = shared.relative_to(package).as_posix()
            item.unlink()
        else:
            sources[item.name] = item.relative_to(package).as_posix()
    manifest['payloadSources'] = sources
    manifest['packagingRevision'] = 2
    (package / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')
    archive = out / (package.name + '.zip')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for p in sorted(package.rglob('*')):
            if p.is_file():
                z.write(p, p.relative_to(out))
    with zipfile.ZipFile(archive) as z:
        if z.testzip():
            raise ValueError('Archive corruption')
        for name, expected in manifest['pluginFiles'].items():
            if sha(z.read(package.name + '/' + sources[name])) != expected:
                raise ValueError('Archived payload mismatch: ' + name)
        if sha(z.read(package.name + '/' + sources['sotm2.zh.prototype.cfg'])) != manifest['configSha256']:
            raise ValueError('Archived configuration mismatch')
    return archive

if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    for name in ('player-zip', 'dll', 'catalog', 'out'):
        parser.add_argument('--' + name, type=Path, required=True)
    parser.add_argument('--source-commit', required=True)
    parser.add_argument('--expected-player-sha256', required=True)
    args = parser.parse_args()
    print(build(args.player_zip, args.dll, args.catalog, args.out, args.source_commit, args.expected_player_sha256))
