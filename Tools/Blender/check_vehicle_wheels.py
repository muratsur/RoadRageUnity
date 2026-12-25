"""Check RRF2 wheel assets, optionally also a folder of -wheelcheck drive logs."""
import math
from pathlib import Path
import re
import struct
import sys

root = Path(__file__).resolve().parents[2]
models = {}
for folder in ('Response','Traffic'):
    for path in (root/'Assets/Resources'/folder).glob('*.bytes'):
        if path.stem.endswith('_rack'):
            continue
        data = path.read_bytes()
        magic,groups,radius,track,count = struct.unpack_from('<4sIffi',data)
        assert magic==b'RRF2' and count in (2,3),path
        axles = struct.unpack_from('<%df'%count,data,20)
        assert axles[0]<0<axles[-1] and axles[-2]<0,path
        assert all(b-a>2*radius for a,b in zip(axles,axles[1:])),path
        offset = 20+count*4
        found = False
        for _ in range(groups):
            slot,n,k = struct.unpack_from('<iii',data,offset)
            offset += 12
            if slot==21:
                assert not found and n>0 and k>0,path
                found = True
                vertices = struct.unpack_from('<%df'%(n*8),data,offset)
                assert all(map(math.isfinite,vertices)),path
                y,z = vertices[1::8],vertices[2::8]
                assert abs(max(y)-radius)<.006 and abs(min(y)+radius)<.006,path
                assert abs(max(z)-radius)<.006 and abs(min(z)+radius)<.006,path
                assert all(.09<u<.91 for u in vertices[6::8]),path
                assert max(struct.unpack_from('<%dI'%k,data,offset+32*n))<n,path
            offset += n*32+k*4
        assert offset==len(data) and found,path
        models[folder+'/'+path.stem] = count*2
assert len(models)>=48
print(len(models),'wheel rigs,',sum(models.values()),'hubs')
if len(sys.argv)>1:
    pattern = re.compile(r'RR_WHEELS (\S+) hubs=(\d+) samples=(\d+) metres=([-\d.]+) rolling=([-\d.]+) steer=([\d.]+) pitch=([\d.]+) roll=([\d.]+) travel=([\d.]+)')
    seen=set()
    for path in sorted(Path(sys.argv[1]).glob('*-road.log')):
        log=path.read_text(errors='replace')
        assert 'RR_QUIT' in log and not re.search('Exception|error|missing',log,re.I),path
        records=pattern.findall(log)
        assert records,path
        for key,hubs,samples,*motion in records:
            distance,rolling,steer,pitch,roll,travel=map(float,motion)
            assert models[key]==int(hubs),key
            assert abs(distance-rolling)<.015,key
            assert steer<40 and pitch<4 and roll<5 and travel<.11,key
            if int(samples)>1:
                seen.add(key)
        print(path.name,len(records),'readings, maximum rolling error',
              round(max(abs(float(row[3])-float(row[4])) for row in records),4),'m')
    print(len(seen),'different models measured in motion')

