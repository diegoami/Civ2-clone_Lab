"""Integration check. Run after dotnet build Lab -c Release."""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
files = root / 'Core.Tests/TestFiles'
dll = root / 'Lab/bin/Release/net9.0/Lab.dll'


def run(out, *args, success=True):
    result = subprocess.run(['dotnet', dll, files/'test_classic.sav', files, out,
                             '1', '7', '100', '90', *args], stdout=subprocess.DEVNULL,
                            stderr=subprocess.PIPE, text=True, timeout=100)
    print(out.name, result.stderr.strip())
    if (result.returncode == 0) != success:
        raise RuntimeError(result.stderr)
    return out / 'record.jsonl'


with tempfile.TemporaryDirectory() as tmp:
    folder = Path(tmp)
    with ThreadPoolExecutor(2) as pool:
        a, b, c = pool.map(run, [folder / x for x in ('a', 'b', 'c')])
    d = run(folder / 'replay', a)
    if len({p.read_bytes() for p in (a,b,c,d)}) != 1:
        raise RuntimeError('recordings differ')
    exports = [p.with_name("player.json").read_bytes() for p in (a,b,c,d)]
    if len(set(exports)) != 1 or any(k in exports[0] for k in (b"state", b"resources", b"save", b"units")):
        raise RuntimeError("player export mismatch or private fields")
    bad = folder / 'modified.jsonl'
    bad.write_text(a.read_text().replace('"found"', '"skip"', 1))
    run(folder / 'bad', bad, success=False)
