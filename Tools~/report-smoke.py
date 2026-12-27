"""Check a real exported report produced by CoreFixture, independently of Unity and .NET."""
import json,pathlib,struct,sys
from html.parser import HTMLParser
def reject_constant(value):
    raise ValueError(f"Invalid JSON number: {value}")

def parse_json(text):
    return json.loads(text, parse_constant=reject_constant)

class Markup(HTMLParser):
    def __init__(self):super().__init__();self.tags=[];self.data=[];self.pre=[];self.in_pre=False
    def handle_starttag(self,t,a):
        self.tags.append(t)
        if t=="pre":self.in_pre=True;self.pre.append("")
    def handle_endtag(self,t):
        if t=="pre":self.in_pre=False
    def handle_data(self,text):
        self.data.append(text)
        if self.in_pre:self.pre[-1]+=text
root=pathlib.Path(sys.argv[1])
dirs=sorted(x for x in root.iterdir() if x.is_dir())
expected_version=parse_json((pathlib.Path(__file__).resolve().parents[1]/'package.json').read_text(encoding='utf-8'))['version']
assert len(dirs)==2,"two distinct runs; existing report must remain"
for p in dirs:
    r=parse_json((p/'report.json').read_text(encoding='utf-8'))
    assert r['version']==expected_version, 'core fallback report version must match package.json'
    assert r['scene']=='Gift <World> & "光🌙"'
    assert r['schema']=='worldcheck/1' and [x['id'] for x in r['findings']]==['WC001','WC007']
    assert all('instanceId' not in x for x in r['findings'])
    assert r['findings'][0]['blocking'] is True and r['findings'][1]['blocking'] is False
    assert r['findings'][1]['path']=='Hall\\入口\n灯'
    assert r['metrics']['particleCapacity']==2**63-1
    assert struct.pack('f',r['settings']['supportDepth'])==struct.pack('f',1.2345678)
    assert r['settings']['disabledWarnings']==['WC021']
    h=Markup();h.feed((p/'report.html').read_text(encoding='utf-8'))
    assert 'world' not in h.tags and 'script' not in h.tags and 'img' not in h.tags
    assert any('Gift <World>' in t for t in h.data)
    assert [parse_json(t) for t in h.pre]==[r['metrics'],r['settings']]
print('2 real report exports checked: JSON, Unicode/escaping, HTML structure, no ephemeral IDs, no overwrite.')

