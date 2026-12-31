"""Developer-only voice asset restore. No Python or download needed at runtime."""
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import tarfile
import tempfile
import zipfile

root = Path(__file__).resolve().parent
dest = root.parent / '运行库' / 'Voice'
dest.mkdir(exist_ok=True)

def digest(data):
    return hashlib.sha256(data).hexdigest()

def restore(src, tmp):
    needed = {}
    for spec in src['items']:
        out = dest / spec['name']
        if out.exists():
            if digest(out.read_bytes()) != spec['sha256']:
                raise RuntimeError('已存在的依赖校验失败，请先核对 '+str(out))
        else:
            needed[spec['member']] = spec
    if not needed:
        return
    path = (Path(sys.argv[1]) / src['name']) if len(sys.argv)>1 else tmp / src['name']
    if len(sys.argv)==1:
        subprocess.run(['curl.exe', '--fail', '--silent', '--show-error', '--location',
                        '--retry', '2', '--max-time', '240', '--output', str(path), src['url']], check=True)
    if digest(path.read_bytes()) != src['sha256']:
        raise RuntimeError('下载内容与锁定版本不同，已停止 '+path.name)

    def write(name, data):
        spec = needed.pop(name)
        if digest(data) != spec['sha256']:
            raise RuntimeError('文件摘要不符 '+name)
        file = dest / spec['name']
        with file.open('xb') as f:
            f.write(data)
        print('已还原', file.name)
    if path.name.endswith('.nupkg'):
        with zipfile.ZipFile(path) as z:
            for n in list(needed):
                write(n, z.read(n))
    elif path.name.endswith('.tar.bz2'):
        with tarfile.open(path,'r|bz2') as z:
            for entry in z:
                n = entry.name.removeprefix('./')
                if entry.isfile() and n in needed:
                    with z.extractfile(entry) as f:
                        write(n, f.read())
    else:
        write(path.name, path.read_bytes())
    if needed:
        raise RuntimeError('缺少模型文件 '+str(list(needed)))

with tempfile.TemporaryDirectory(prefix='TACLINK-') as temp:
    for source in json.loads((root/'voice-models.json').read_text(encoding='utf-8')):
        restore(source, Path(temp))
