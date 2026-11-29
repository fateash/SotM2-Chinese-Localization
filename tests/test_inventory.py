import copy,sys,unittest,re,collections
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'tools'))
import catalog as c
import inventory as i
import sync_inventory as s

class InventoryTests(unittest.TestCase):
 def setUp(self):
  self.data=c.load(ROOT/'baseline/inventory.json');self.rows=i.snapshot(ROOT/'inventory-translations',self.data)
  self.config=c.load(ROOT/'paratranz-inventory.json')
  # Stable test fixture; production snapshot may gain translations at any time.
  legacy=c.snapshot((ROOT/'translations').glob('*.json'))
  for key,row in self.rows.items():
   row.update(translation=legacy.get(key,{}).get('translation',''),stage=legacy.get(key,{}).get('stage',0))
 def test_all_sources_and_legacy_translations_preserved(self):
  out,r=i.build(self.data,self.rows)
  old,_=c.compile_catalog(c.load(ROOT/'baseline/registry.json'),c.snapshot((ROOT/'translations').glob('*.json')),'translated')
  self.assertEqual(len(self.rows),2641);self.assertEqual(len(self.config['files']),52)
  self.assertEqual(out['Ui'],old['Ui']);self.assertEqual(set(map(str,out['Cards'])),set(map(str,old['Cards'])))
  self.assertEqual(out['Display'],[]);self.assertEqual(r['included'],89)
 def test_new_translation_routes_and_crlf(self):
  e=next(e for e in self.data['entries'] if e['route']=='card-exact' and e['objectName']=='Flavor Text Label' and '{BR}' in e['original'])
  self.rows[e['key']].update(translation='译文'+e['original'],stage=1)
  out,_=i.build(self.data,self.rows)
  self.assertTrue(any('\r\n' in x['Source'] and x['Source'].startswith('“') and x['Card']==e['card'] for x in out['Display']))
 def test_changed_original_rejected(self):
  next(iter(self.rows.values()))['original']='changed'
  with self.assertRaises(c.Invalid):i.build(self.data,self.rows)
 def test_probe_markers_rejected(self):
  row=self.rows['ui.label.0001'];row['translation']='名·取消'
  with self.assertRaises(c.Invalid):i.build(self.data,self.rows)
 def test_held_inventory_never_emitted(self):
  e=next(e for e in self.data['entries'] if e['route']=='inventory')
  self.rows[e['key']].update(translation='暂存译文',stage=5)
  out,r=i.build(self.data,self.rows);self.assertTrue(any(x['key']==e['key'] and x['reason']!='empty' for x in r['skipped']))
  self.assertNotIn('暂存译文',str(out))
 def test_malformed_source_held(self):
  rows=[e for e in self.data['entries'] if e.get('holdReason')=='source-markup-needs-review']
  self.assertEqual(len(rows),2);self.assertTrue(all(e['route']=='inventory' for e in rows))
 def test_smoke_authored_markup_exception_is_scoped(self):
  rows=i.snapshot(ROOT/'inventory-translations',self.data)
  out,report=i.build(self.data,rows)
  q=[e for e in out['Display'] if e['Card']=='SmokeBombs' and e['ObjectName']=='Flavor Text Label']
  self.assertEqual(len(q),12)
  self.assertTrue(any('<b>right<b>' in e['Source'] for e in q))
  self.assertTrue(all('<b>正好</b>' in e['Target'] for e in q))
  self.assertFalse(any(e['key']==i.SMOKE_KEY for e in report['skipped']))
  entry=next(e for e in self.data['entries'] if e['key']==i.SMOKE_KEY)
  for field,value in [('card','OtherCard'),('objectName','Body Label'),('original',i.SMOKE_SOURCE+'!'),('authoredMarkupRepair','generic')]:
   bad=copy.deepcopy(entry);bad[field]=value
   with self.subTest(field=field),self.assertRaises(c.Invalid):i.validation_source(bad)
  with self.assertRaises(c.Invalid):c.validate_text(i.SMOKE_SOURCE,rows[i.SMOKE_KEY]['translation'],'display')

 def test_ankylosaurus_authored_markup_exception_is_scoped(self):
  rows=i.snapshot(ROOT/'inventory-translations',self.data)
  out,report=i.build(self.data,rows)
  q=[e for e in out['Display'] if e['Card']=='CorneredAnkylosaurus' and e['ObjectName']=='Flavor Text Label']
  self.assertEqual(len(q),12)
  self.assertTrue(any('<b>cannot<b>' in e['Source'] for e in q))
  self.assertTrue(all('<b>绝不会熄灭</b>' in e['Target'] for e in q))
  self.assertFalse(any(e['key']==i.ANKY_KEY for e in report['skipped']))
  entry=next(e for e in self.data['entries'] if e['key']==i.ANKY_KEY)
  for field,value in [('card','OtherCard'),('objectName','Body Label'),('original',i.ANKY_SOURCE+'!'),('authoredMarkupRepair','generic')]:
   bad=copy.deepcopy(entry);bad[field]=value
   with self.subTest(field=field),self.assertRaises(c.Invalid):i.validation_source(bad)
  with self.assertRaises(c.Invalid):c.validate_text(i.ANKY_SOURCE,rows[i.ANKY_KEY]['translation'],'display')

 def test_path_escape_rejected(self):
  self.data['entries'][0]['file']='../escape.json'
  with self.assertRaises(c.Invalid):i.registry(self.data)
 def test_title_and_phase_compilation(self):
  for e in self.data['entries']:
   if (e['route']=='card-style' and e['original']=='Galvanize') or (e['route']=='phase' and e['original']=='Start'):
    self.rows[e['key']].update(translation='测试标题' if e['route']=='card-style' else '开始阶段',stage=5)
  out,_=i.build(self.data,self.rows)
  self.assertTrue(any(x['Mode']=='style' and x['Style']=='PowerTitle' and x['Card']=='LegacyCharacter' for x in out['Display']))
  self.assertTrue(any(x['Mode']=='phase-inline' and x['Source']=='START PHASE' for x in out['Display']))

 def test_production_rules_do_not_add_literal_numbers(self):
  # Check actual translations, including held events/variants/Collection.
  # The source uses an em dash as a minus in Invasion of Earth; compare its
  # arithmetic sign as minus while retaining the untouched source text.
  rows=i.snapshot(ROOT/'inventory-translations',self.data)
  def literals(text):
   raw=re.findall(r'[+\-−—]?\d+(?:\.\d+)?',c.TOKEN.sub('',text))
   return collections.Counter(x.replace('—','−').replace('-','−') for x in raw)
  for e in self.data['entries']:
   if e['kind']!='rules.body' or not rows[e['key']]['translation'].strip():continue
   with self.subTest(key=e['key']):
    self.assertEqual(literals(e['original']),literals(rows[e['key']]['translation']))

class MigrationTests(unittest.TestCase):
 setUp=InventoryTests.setUp
 def fake(self,unknown=False):
  groups=s.grouped(self.data);files={};self.writes=[];next_id=4000000
  for name,fid in self.config['files'].items():
   if fid is None:continue
   rows=[copy.deepcopy(self.rows[e['key']]) for e in groups[name] if self.rows[e['key']]['translation']]
   if unknown and name=='heroes/Legacy.json':rows.append(dict(key='user.extra',original='Unknown',translation='保留',stage=5))
   files[name]=dict(meta=dict(name=name,id=fid,modifiedAt='v1',total=len(rows)),rows=rows)
  def request(path,method='GET',payload=None):
   nonlocal next_id
   if method=='POST':
    self.writes.append(copy.deepcopy(payload));name=payload['filename']
    self.assertTrue(all('translation' not in r and 'stage' not in r for r in payload['items']))
    if name not in files:
     files[name]=dict(meta=dict(name=name,id=next_id,modifiedAt='v1',total=0),rows=[]);next_id+=1
    else:self.assertTrue(payload['incremental'])
    prior={r['key']:r for r in files[name]['rows']}
    files[name]['rows']=[dict(r,translation=prior.get(r['key'],{}).get('translation',''),stage=prior.get(r['key'],{}).get('stage',0)) for r in payload['items']]
    files[name]['meta'].update(modifiedAt='v2',total=len(files[name]['rows']));return files[name]['meta']
   if path.endswith('/files'):return [copy.deepcopy(f['meta']) for f in files.values()]
   fid=int(path.split('/')[-2]);return copy.deepcopy(next(f['rows'] for f in files.values() if f['meta']['id']==fid))
  return request
 def test_full_additive_migration_preserves_89(self):
  result,resolved=s.migrate(self.config,self.data,self.fake(),True)
  self.assertEqual(len(result),52);self.assertEqual(sum(map(len,result.values())),2641)
  self.assertEqual(resolved['files']['heroes/Legacy.json'],3595650)
  self.assertEqual(len(self.writes),52)
  new={r['key']:r for rows in result.values() for r in rows}
  for k,r in self.rows.items():self.assertEqual((new[k]['translation'],new[k]['stage']),(r['translation'],r['stage']))
 def test_preflight_failure_performs_no_writes(self):
  with self.assertRaises(c.Invalid):s.migrate(self.config,self.data,self.fake(True),True)
  self.assertEqual(self.writes,[])
 def test_plan_is_read_only(self):
  plan=s.migrate(self.config,self.data,self.fake(),False)
  self.assertEqual(len(plan),52);self.assertEqual(self.writes,[])
 def test_incomplete_remote_pull_rejected(self):
  with self.assertRaises(c.Invalid):s.pull(self.config,self.data,self.fake())

 def test_current_complete_snapshot_pulls_without_losing_held_templates(self):
  # Exercise the strict sync boundary with the real expanded source inventory,
  # including review states and C#-bound templates that must stay out of the catalog.
  source=i.snapshot(ROOT/'inventory-translations',self.data)
  groups=s.grouped(self.data)
  files=[dict(id=fid,name=name,modifiedAt='snapshot',updatedAt='snapshot',total=len(groups[name]))
         for name,fid in self.config['files'].items()]
  self.assertTrue(all(type(f['id']) is int for f in files))
  def request(path):
   if path.endswith('/files'):return copy.deepcopy(files)
   fid=int(path.split('/')[-2]);name=next(f['name'] for f in files if f['id']==fid)
   return [copy.deepcopy(source[e['key']]) for e in groups[name]]
  result,resolved=s.pull(self.config,self.data,request)
  self.assertEqual(resolved,self.config)
  pulled={r['key']:r for rows in result.values() for r in rows}
  self.assertEqual(pulled,source)
  held=[e for e in self.data['entries'] if e['file'] in
        {'dynamic/rendered-display-templates.json','shared/damage-types.json'}]
  self.assertEqual(len(held),30)
  self.assertTrue(all(e['route']=='inventory' for e in held))
  _,report=i.build(self.data,pulled)
  skipped={r['key'] for r in report['skipped']}
  self.assertTrue(all(e['key'] in skipped for e in held))

class UploadEncodingTests(unittest.TestCase):
 def test_nested_new_file_uses_separate_folder_and_basename(self):
  body,ct=s.encode_payload('/projects/21585/files','POST',{'filename':'shared/phases.json','items':[{'key':'a','original':'Start','context':'阶段'}]})
  text=body.decode('utf-8');self.assertTrue(ct.startswith('multipart/form-data; boundary='))
  self.assertIn('name="path"\r\n\r\nshared/\r\n',text)
  self.assertIn('filename="phases.json"',text);self.assertNotIn('filename="shared/',text)
  self.assertNotIn('"translation"',text);self.assertNotIn('"stage"',text)
 def test_existing_file_update_keeps_incremental_json(self):
  body,ct=s.encode_payload('/projects/21585/files/3595650','POST',{'filename':'heroes/Legacy.json','items':[],'incremental':True})
  self.assertEqual(ct,'application/json');self.assertTrue(__import__('json').loads(body)['incremental'])
