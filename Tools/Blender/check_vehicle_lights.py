"""Check road lamp geometry and optional live -lampcheck drive logs."""
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

def check_model(path):
    data = path.read_bytes()
    magic, count = struct.unpack_from('<4sI', data)
    assert magic == b'RRF2', path
    radius,track,axles = struct.unpack_from('<ffi',data,8)
    assert .25<radius<.7 and .6<track<1.2 and axles in (2,3),path
    offset = 20+4*axles
    groups = {}
    for _ in range(count):
        slot, vertices, indices = struct.unpack_from('<iii', data, offset)
        offset += 12
        assert 3 <= vertices <= 65535 and indices % 3 == 0, path
        if 17 <= slot <= 20:
            values = struct.unpack_from('<%df' % (vertices*8), data, offset)
            groups[slot] = (values[0::8], values[2::8])
        offset += 32*vertices + 4*indices
    assert offset == len(data) and set(groups) == {17,18,19,20}, path
    for circuit,(x,z) in groups.items():
        if circuit == 17:
            assert min(z)>1 and min(x)<0<max(x), path
        elif circuit == 18:
            assert max(z)<0 and min(x)<0<max(x), path
        else:
            assert min(z)<-1 and max(z)>1, path
            assert max(x)<0 if circuit==19 else min(x)>0, path

def check_drive(path):
    text = path.read_text(encoding='utf-8',errors='replace')
    assert 'RR_QUIT' in text and not re.search(r'Exception|error|missing lamp',text,re.I),path
    assert 'low=True projected=True' in text, path
    last = {}
    lit = set()
    turns = brakes = 0
    for name,time,brake,left,right in re.findall(
            r'RR_LAMP_EVENT (.*?) t=([0-9.]+) kph=\S+ brake=(\w+) left=(\w+) right=(\w+)',text):
        assert not (left==right=='True'), (name,time)
        brakes += brake=='True'
        signal = (right=='True')-(left=='True')
        previous,started = last.get(name,(0,0))
        if signal and (signal!=previous or name not in lit):
            assert previous==0 or float(time)-started>=.63, (name,time,started)
            turns += 1
            last[name] = signal,float(time)
            lit.add(name)
        elif not signal:
            lit.discard(name)
    print(path.name,turns,'indicator pulses,',brakes,'events with braking')
    return turns,brakes

if __name__ == '__main__':
    for folder,expected in [('Traffic',40),('Response',8)]:
        files = [p for p in (ROOT/'Assets/Resources'/folder).glob('*.bytes')
                 if not p.stem.endswith('_rack')]
        assert len(files)>=expected
        for path in files:
            check_model(path)
        print(folder,len(files),'lamp layouts verified')
    if len(sys.argv)>1:
        runs = list(Path(sys.argv[1]).glob('*-road.log'))
        assert runs,'Expected -lampcheck rain drive logs'
        results = [check_drive(p) for p in runs]
        assert all(sum(group)>0 for group in zip(*results))

