"""Check a real exported report produced by CoreFixture, independently of Unity and .NET."""
import json,pathlib,sys
from html.parser import HTMLParser
class Markup(HTMLParser):
    def __init__(self):super().__init__();self.tags=[];self.data=[]
    def handle_starttag(self,t,a):self.tags.append(t)
    def handle_data(self,text):self.data.append(text)
root=pathlib.Path(sys.argv[1])
dirs=sorted(x for x in root.iterdir() if x.is_dir())
assert len(dirs)==2,"two distinct runs; existing report must remain"
for p in dirs:
    r=json.loads((p/'report.json').read_text(encoding='utf-8'))
    assert r['scene']=='Gift <World> & "光🌙"'
    assert r['schema']=='worldcheck/1' and [x['id'] for x in r['findings']]==['WC001','WC007']
    assert all('instanceId' not in x for x in r['findings'])
    assert r['findings'][0]['blocking'] is True and r['findings'][1]['blocking'] is False
    assert r['findings'][1]['path']=='Hall\\入口\n灯'
    h=Markup();h.feed((p/'report.html').read_text(encoding='utf-8'))
    assert 'world' not in h.tags and 'script' not in h.tags and 'img' not in h.tags
    assert any('Gift <World>' in t for t in h.data)
print('2 real report exports checked: JSON, Unicode/escaping, HTML structure, no ephemeral IDs, no overwrite.')

