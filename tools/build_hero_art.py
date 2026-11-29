"""Compile frozen art for lazy Unity loading; do not redraw the approved masters."""
import argparse
import hashlib
import json
from pathlib import Path
import zipfile
from PIL import Image
import etcpak

ROOT=Path(__file__).resolve().parents[1]

def encode_pixels(image):
    """Drop alpha only when every pixel is fully opaque; preserve all colors."""
    rgba=image.convert('RGBA').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    if rgba.getchannel('A').getextrema()==(255,255):
        return '.rgb',rgba.convert('RGB').tobytes()
    return '.rgba',rgba.tobytes()

def encode_deckback_bc1(image):
    """Opaque native-resolution BC1, with edge padding outside the visible sprite.

    Rows are arranged in Unity bottom-up order before padding. Padding therefore
    lies above/right of the sprite; its original rect remains (0,0,width,height).
    """
    image=image.convert('RGBA')
    if image.getchannel('A').getextrema()!=(255,255):
        raise ValueError('BC1 deckback must be fully opaque')
    image=image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    w,h=image.size;tw=(w+3)//4*4;th=(h+3)//4*4
    padded=Image.new('RGBA',(tw,th));padded.paste(image,(0,0))
    if tw>w:padded.paste(image.crop((w-1,0,w,h)).resize((tw-w,h)),(w,0))
    if th>h:padded.paste(padded.crop((0,h-1,tw,h)).resize((tw,th-h)),(0,h))
    raw=etcpak.compress_bc1(padded.tobytes(),tw,th)
    if len(raw)!=tw*th//2:raise ValueError('BC1 payload length')
    return raw

def build(source, output):
    entries=json.loads((source/'manifest.json').read_text())['entries']
    if len(entries)!=36 or len({(r['kind'],r['sprite']) for r in entries})!=36:
        raise ValueError('Expected 36 unique hero assets')
    for row in entries:
        path=source/row['file']
        if hashlib.sha256(path.read_bytes()).hexdigest()!=row['sourceSha256']:
            raise ValueError('Artwork differs from frozen source: '+row['file'])
    if any(r['kind']=='logo' for r in entries):raise ValueError('Standalone hero logos must not ship')
    if any(sum(r['kind']==kind for r in entries)!=12 for kind in ('front','deckback','thumbnail')):raise ValueError('Expected twelve assets of each runtime kind')
    raw={}
    for row in entries:
        if row['kind'] not in ('front','deckback','thumbnail'):raise ValueError('Unknown role')
        with Image.open(source/row['file']) as image:
            if image.size!=(row['width'],row['height']):raise ValueError('Native dimensions changed')
            if row['kind']=='deckback':suffix,pixels='.bc1',encode_deckback_bc1(image)
            else:suffix,pixels=encode_pixels(image)
            raw[row['kind']+'/'+row['sprite']+suffix]=pixels
    output.parent.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(output,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=9) as archive:
        for key in sorted(raw):
            info=zipfile.ZipInfo(key,(2026,11,29,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED
            archive.writestr(info,raw[key],compresslevel=9)
    return output

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--source',type=Path,default=ROOT/'art/hero-art')
    parser.add_argument('--out',type=Path,default=ROOT/'build/hero-art.zip')
    args=parser.parse_args();print(build(args.source,args.out))
