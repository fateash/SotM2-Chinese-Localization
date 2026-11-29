"""Internal hero-art test kit using the accepted 0.1.45 content/runtime."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

ROOT=Path(__file__).resolve().parents[1]
VERSION='0.1.46-rc.5'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def build(dll,base,art,out,commit):
    accepted=base/'BepInEx/plugins/SotM2ChinesePrototype'
    lock=json.loads((ROOT/'release/content-lock.json').read_text())
    for name,expected in lock['files'].items():
        if sha(accepted/name)!=expected:raise ValueError('Accepted content changed: '+name)
    if sha(ROOT/'probe/dynamic-pilot.json')!=lock['displayRulesSha256']:raise ValueError('Display rules changed')
    runtime=json.loads((ROOT/'release/runtime-lock.json').read_text())
    for name,expected in runtime['files'].items():
        if sha(base/name)!=expected:raise ValueError('Runtime changed: '+name)
    package=out/('SotM2-Hero-Art-Test-'+VERSION)
    payload=package/'payload';payload.mkdir(parents=True,exist_ok=False)
    sources={name:accepted/name for name in lock['files']}
    sources.update({'SotM2ChinesePrototype.dll':dll,'surface-probe.json':ROOT/'probe/dynamic-pilot.json','hero-art.zip':art})
    for name,source in sources.items():shutil.copy2(source,payload/name)
    config=payload/'sotm2.zh.prototype.cfg';config.write_bytes(b'[Prototype]\r\nEnableChinese = true\r\n')
    shutil.copy2(ROOT/'probe/Manage-Names.ps1',package/'Manage.ps1')
    shutil.copy2(ROOT/'docs/HERO-ART-TEST-0.1.46.md',package/'使用说明.md')
    required=['BepInEx/core/BepInEx.Unity.IL2CPP.dll','BepInEx/core/Il2CppInterop.Runtime.dll','BepInEx/interop/Sentinels2.dll','BepInEx/interop/Sentinels2Engine.dll','BepInEx/interop/Unity.TextMeshPro.dll']
    manifest=dict(version=VERSION,buildId='26880829',liveStatus='pending-user-test',sourceCommit=commit,
        dllSha256=sha(dll),probeSha256=sha(sources['surface-probe.json']),gameFiles=runtime['gameFiles'],
        pluginFiles={n:sha(payload/n) for n in sources},configSha256=sha(config),
        runtimeFiles={n:sha(base/n) for n in required},installationMode='clean-project-payload',
        baseline='0.1.45-rc.1-installer-revision-2',imageReplacementScope='12-static-base-fronts+12-full-deckbacks+12-thumbnails+accepted-villains',
        knownLimitations=['static-base-fronts-pending-live-test','FirstAppearance-and-incapacitated-front-art-not-in-this-batch','animated-portraits-separate-layer-out-of-scope'],artworkEncoding='full-deckback-BC1-native-front-thumbnail-RGB24-deflate9',
        artworkManifestSha256=sha(ROOT/'art/hero-art/manifest.json'),
        heroArtKeys=sorted(r['kind']+'/'+r['sprite'] for r in json.loads((ROOT/'art/hero-art/manifest.json').read_text())['entries']))
    (package/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
    for filename,action in [('01-Clean-And-Install.cmd','CleanInstall'),('02-Verify-Clean-State.cmd','Verify'),('03-Collect-Evidence.cmd','Collect'),('04-Restore-Previous.cmd','Restore')]:
        (package/filename).write_bytes(('@echo off\r\npowershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Manage.ps1" -Action '+action+'\r\nset "rc=%errorlevel%"\r\npause\r\nexit /b %rc%\r\n').encode('ascii'))
    archive=out/(package.name+'.zip')
    with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
        for p in sorted(package.rglob('*')):
            if p.is_file():z.write(p,p.relative_to(out))
    with zipfile.ZipFile(archive) as z:
        if z.testzip():raise ValueError('Archive corruption')
        for name,expected in manifest['pluginFiles'].items():
            if hashlib.sha256(z.read(package.name+'/payload/'+name)).hexdigest()!=expected:raise ValueError('Archived payload mismatch')
    return archive

if __name__=='__main__':
    p=argparse.ArgumentParser()
    for arg in ('dll','base','art','out'):p.add_argument('--'+arg,type=Path,required=True)
    p.add_argument('--source-commit',required=True)
    a=p.parse_args();print(build(a.dll,a.base,a.art,a.out,a.source_commit))
