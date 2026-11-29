"""Check the shipped native-size assets and both independent composition sizes."""
import hashlib, json, sys, tempfile, unittest, zipfile
from pathlib import Path
from PIL import Image, ImageChops, ImageStat
import texture2ddecoder
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'tools'))
import build_hero_art

class HeroArtTests(unittest.TestCase):
    def test_native_composites_round_trip_and_frozen_logo_sources(self):
        source=ROOT/'art/hero-art'
        entries=json.loads((source/'manifest.json').read_text())['entries']
        with tempfile.TemporaryDirectory() as tmp:
            archive=build_hero_art.build(source,Path(tmp)/'art.zip')
            with zipfile.ZipFile(archive) as z:
                self.assertEqual(len(z.namelist()),36)
                self.assertIsNone(z.testzip())
                self.assertFalse(any(n.startswith('logo/') or 'Logo' in n for n in z.namelist()))
                masters={r['owner']:r for r in json.loads((source/'frozen-masters.json').read_text())['entries']}
                for row in entries:
                    with self.subTest(owner=row['owner'],kind=row['kind']):
                        if row['kind']=='deckback':
                            w,h=row['width'],row['height'];tw=(w+3)//4*4;th=(h+3)//4*4
                            raw=z.read(row['kind']+'/'+row['sprite']+'.bc1')
                            self.assertEqual(len(raw),tw*th//2)
                            actual=Image.frombytes('RGBA',(tw,th),texture2ddecoder.decode_bc1(raw,tw,th),'raw','BGRA').crop((0,0,w,h)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                            self.assertEqual(actual.getchannel('A').getextrema(),(255,255))
                            with Image.open(source/row['file']) as original:
                                delta=ImageChops.difference(actual.convert('RGB'),original.convert('RGB'))
                                self.assertLess(max(ImageStat.Stat(delta).rms),15,'compressed color/orientation guard')
                        else:
                            raw=z.read(row['kind']+'/'+row['sprite']+'.rgb')
                            self.assertEqual(len(raw),row['width']*row['height']*3)
                            actual=Image.frombytes('RGB',(row['width'],row['height']),raw).convert('RGBA').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                            with Image.open(source/row['file']) as original:
                                self.assertEqual(actual.tobytes(),original.convert('RGBA').tobytes())
                        master=masters[row['owner']]
                        self.assertEqual(row['masterSha256'],master['sourceSha256'])
                        self.assertEqual(hashlib.sha256((source/master['file']).read_bytes()).hexdigest(),master['sourceSha256'])
    def test_changed_composite_is_rejected(self):
        source=ROOT/'art/hero-art';data=json.loads((source/'manifest.json').read_text())
        for row in data['entries']:row['file']=str((source/row['file']).resolve())
        data['entries'][0]['sourceSha256']='0'*64
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp);(p/'manifest.json').write_text(json.dumps(data))
            with self.assertRaisesRegex(ValueError,'frozen source'):build_hero_art.build(p,p/'out.zip')

    def test_alpha_is_dropped_only_for_fully_opaque_images(self):
        image=Image.new('RGBA',(3,2),(17,93,151,255))
        for alpha in (255,254,127,0):
            image.putpixel((1,0),(23,71,233,alpha))
            suffix,raw=build_hero_art.encode_pixels(image)
            self.assertEqual(suffix,'.rgb' if alpha==255 else '.rgba')
            mode=suffix[1:].upper()
            actual=Image.frombytes(mode,image.size,raw).convert('RGBA').transpose(Image.Transpose.FLIP_TOP_BOTTOM)
            self.assertEqual(actual.tobytes(),image.tobytes())

    def test_bc1_padding_and_orientation(self):
        # Keep color regions on block boundaries: this tests row order/padding,
        # not BC1's lossy fit of opposing saturated colors inside one block.
        image=Image.new('RGBA',(5,9),(255,0,0,255))
        image.paste((0,0,255,255),(0,5,5,9))
        raw=build_hero_art.encode_deckback_bc1(image)
        self.assertEqual(len(raw),8*12//2)
        actual=Image.frombytes('RGBA',(8,12),texture2ddecoder.decode_bc1(raw,8,12),'raw','BGRA').crop((0,0,5,9)).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        self.assertGreater(actual.getpixel((0,0))[0],200)
        self.assertLess(actual.getpixel((0,0))[2],30)
        self.assertGreater(actual.getpixel((4,8))[2],200)
        self.assertLess(actual.getpixel((4,8))[0],30)
        self.assertEqual(actual.getchannel('A').getextrema(),(255,255))

    def test_bc1_rejects_transparency(self):
        image=Image.new('RGBA',(8,8),(255,0,0,255));image.putpixel((1,1),(255,0,0,254))
        with self.assertRaisesRegex(ValueError,'fully opaque'):build_hero_art.encode_deckback_bc1(image)
