"""Reproduce ZIP/TGZ from package source. Uses only Python 3 standard library."""
import argparse,gzip,hashlib,io,json,os,pathlib,tarfile,uuid,zipfile
from datetime import datetime, timedelta
P=pathlib.Path(__file__).resolve().parents[1]
def zip_time(data):
    # Unity can reuse cached scripts when a replacement ZIP preserves mtimes.
    # Use a stable content fingerprint in ZIP's two-second time slots (1990–2019).
    slots = (datetime(2020,1,1) - datetime(1990,1,1)).days * 43200
    slot = int.from_bytes(hashlib.sha256(data).digest()[:8], 'big') % slots
    return (datetime(1990,1,1) + timedelta(seconds=2*slot)).timetuple()[:6]

def meta(rel, folder):
    guid=uuid.uuid5(uuid.NAMESPACE_URL,'com.pasukalu.worldcheck/'+rel).hex
    ext=pathlib.PurePosixPath(rel).suffix
    body='fileFormatVersion: 2\nguid: '+guid+'\n'
    if folder: body+='folderAsset: yes\n'
    kind='DefaultImporter' if folder else {'.cs':'MonoImporter','.asmdef':'AssemblyDefinitionImporter','.md':'TextScriptImporter'}.get(ext,'DefaultImporter')
    if rel=='package.json': kind='PackageManifestImporter'
    body+=kind+':\n  externalObjects: {}\n'
    if kind=='MonoImporter':body+='  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n'
    return (body+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n').encode()
def main():
    ap=argparse.ArgumentParser();ap.add_argument('destination',type=pathlib.Path);a=ap.parse_args()
    out=a.destination.resolve()
    if out==P or P in out.parents: raise SystemExit('Choose an output directory outside the package.')
    out.mkdir(parents=True,exist_ok=True); files={}
    for p in sorted(P.rglob('*')):
        rel=p.relative_to(P).as_posix()
        if any(x.startswith('.') or x=='__pycache__' for x in p.relative_to(P).parts) or p.is_symlink(): continue
        if p.is_file():files[rel]=p.read_bytes()
        if not any(x.endswith('~') for x in p.relative_to(P).parts) and p.suffix!='.meta' and not pathlib.Path(str(p)+'.meta').exists():files[rel+'.meta']=meta(rel,p.is_dir())
    ver=json.loads(files['package.json'])['version']
    paths=[out/('WorldCheck-for-VRChat-'+ver+'.zip'),out/('com.pasukalu.worldcheck-'+ver+'.tgz')]
    with zipfile.ZipFile(paths[0],'w') as z:
        for name,data in sorted(files.items()):
            entry=zipfile.ZipInfo(name,date_time=zip_time(data));entry.compress_type=zipfile.ZIP_DEFLATED;entry.create_system=3;entry.external_attr=(0o100755 if name.endswith('.sh') else 0o100644)<<16;z.writestr(entry,data)
    with paths[1].open('wb') as dest,gzip.GzipFile(filename='',mode='wb',fileobj=dest,mtime=0) as gz,tarfile.open(mode='w',fileobj=gz) as tf:
        for name,data in sorted(files.items()):
            info=tarfile.TarInfo('package/'+name);info.size=len(data);info.mode=0o755 if name.endswith('.sh') else 0o644;tf.addfile(info,io.BytesIO(data))
    for p in paths: print(hashlib.sha256(p.read_bytes()).hexdigest(),p.name)
if __name__=='__main__':main()

