"""Closed Manhattan route. Run bake_park_avenue.py and bake_east_river.py
with --fetch first, then python Tools/Terrain/bake_manhattan_loop.py --fetch.
OSRM/OpenStreetMap directions and fdr_line.json are checked in for stable turns.
All lengths in metres. NYC Building Footprints ground and roof measurements in feet.
"""
import json
import struct
import sys
from urllib.parse import urlencode
from urllib.request import urlretrieve
import numpy as np
from bake_park_avenue import CACHE, OUT

HERE = OUT.parents[4] / 'Tools/Terrain'
AREAS = dict(Harlem='40.811,-73.958,40.784,-73.929', Midtown='40.768,-74.009,40.747,-73.972',
             Battery='40.723,-74.021,40.699,-73.972', Village='40.748,-74.015,40.722,-73.969',
             River='40.786,-73.973,40.742,-73.935')


def load(path):
    return json.loads(path.read_bytes())


def chain(p):
    return np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]


def sample(s, points, at):
    return np.column_stack([np.interp(at,s,v) for v in points.T])


def smooth(data, sigma):
    weights = np.exp(-.5*(np.arange(-4*sigma,4*sigma+1)/sigma)**2)
    return np.convolve(np.pad(data,4*sigma,mode='wrap'),weights/weights.sum(),mode='valid')


def bake():
    roads = load(CACHE/'ParkRoads.json')
    def ends(name):
        return {tuple(v) for r in roads if r['full_street_name'].split()==name.split()
                for line in r['the_geom']['coordinates'] for v in (line[0],line[-1])}
    ave=ends('PARK AVE')
    endpoints=np.array([np.mean(list(ave & ends(f'E {i} ST')),axis=0) for i in (46,96)])
    with OUT.open('rb') as f:
        _,count,total=struct.unpack('<4sII',f.read(12))
        streets=np.frombuffer(f.read(8*count),'<f4').reshape(-1,2)
        park=[]
        for _ in range(total):
            key,d,h,year,n=struct.unpack('<iffHH',f.read(16))
            park.append((key,d,np.frombuffer(f.read(8*n),'<f4').reshape(-1,2)))
    park_end=float(streets[-1,0])
    scale=np.array([84450.,111050.])
    up=(endpoints[1]-endpoints[0])*scale
    scale*=park_end/np.linalg.norm(up)
    up/=np.linalg.norm(up)
    def project(p):
        return ((np.asarray(p)[...,:2]-endpoints[0])*scale) @ np.array([[up[1],up[0]],[-up[0],up[1]]])

    north=load(HERE/'manhattan_harlem.json')
    west=load(HERE/'manhattan_midtown.json')
    fdr=project(load(HERE/'fdr_line.json'))
    join=int(np.argmin(np.linalg.norm(fdr-project(west[0]['line'][0]),axis=1)))
    line=[np.array([0.,0.]),np.array([0.,park_end])]
    events=[]
    stops=[]
    def add(leg):
        events.append((len(line),leg['name']))
        line.extend(project(leg['line']))
        if leg['name'] not in ('','Harlem River Drive','FDR Drive'):
            stops.extend(project(leg['junctions']))
    for leg in north:
        if leg['name']=='FDR Drive': break
        add(leg)
    first=len(line)
    line.extend(fdr[:join+1])
    for leg in west:
        if leg['name']=='Park Avenue': break
        add(leg)
    line.append(np.zeros(2))
    raw=chain(np.asarray(line))
    # Convolve the closed line across its seam, then reparameterise by arc
    # length. A 27 m wide racing surface cannot turn on a sharp street node.
    metres=np.linspace(0,raw[-1],round(raw[-1]),endpoint=False)
    q=sample(raw,np.asarray(line),metres)
    q=np.column_stack([smooth(v,24) for v in q.T])
    q=np.vstack((q,q[0]))
    dist=chain(q)
    offset=1000-np.interp(1000,np.r_[metres,raw[-1]],dist)
    length=round(dist[-1]/2)*2
    def station(d):
        return (np.interp(d,np.r_[metres,raw[-1]],dist)+offset)%length
    s=np.arange(0,length,2)
    xy=sample(dist,q,(s-offset)%dist[-1])
    # Absorb sub-metre rounding in the last block before closing the lap.
    err=length-dist[-1]
    xy=sample(dist,q,(s-offset-err*np.clip((s-length+220)/220,0,1))%dist[-1])
    vel=np.roll(xy,-1,axis=0)-xy
    turn=np.abs(np.diff(np.unwrap(np.arctan2(vel[:,1],vel[:,0]))))
    print('length',length,'min radius',2/turn.max(),'step bounds',np.linalg.norm(vel,axis=1).min(),np.linalg.norm(vel,axis=1).max())
    assert 2/turn.max()>20
    assert np.max(np.abs(xy[60:1950,1]-s[60:1950]))<.01
    fdr_start=station(raw[first])
    fdr_dist=chain(fdr)
    def from_fdr(d):
        return float(station(raw[first]+d*fdr_dist[-1]/23084.81))
    events=[(float(station(raw[i])),name) for i,name in events]
    print(events)
    water_start=events[-3][0]
    water_end=events[-1][0]
    junctions=[]
    for p in stops:
        i=np.argmin(np.sum((xy-p)**2,axis=1))
        if 4030<s[i]<length-55 and np.linalg.norm(xy[i]-p)<8 and (not junctions or s[i]>junctions[-1]+35):
            junctions.append(float(s[i]))
    labels=[(0,'Park Avenue · Midtown'),(890,'East 57th Street'),(1560,'Upper East Side'),
            (park_end-55,'East 96th Street')]+[(d,n) for d,n in events if n and n!='Park Avenue']
    for row in OUT.with_name('fdr_places.txt').read_text().splitlines():
        d,name=row.split(' ',1)
        if float(d)<20500: labels.append((from_fdr(float(d)),name.split('|')[0]))
    labels.sort()
    # Nearby footprint ground elevations give a robust street grade. On the
    # waterfront use the game's existing FDR deck profile above mean water.
    records={}
    for area,box in AREAS.items():
        path=CACHE/f'LoopBuildings{area}.json'
        if '--fetch' in sys.argv:
            query=urlencode({'$select':'the_geom,height_roof,doitt_id,construction_year,ground_elevation',
                '$where':f'within_box(the_geom,{box}) AND height_roof > 0 AND bin between 1000000 and 1999999','$limit':30000})
            urlretrieve('https://data.cityofnewyork.us/resource/5zhs-2jue.json?'+query,path)
        data=load(path)
        assert 0<len(data)<30000
        records.update({int(r['doitt_id']):r for r in data})
    years={r['doitt_id']:r for r in load(CACHE/'ParkYears.json')}
    for r in load(CACHE/'ParkBuildings.json'):
        records.setdefault(int(r['doitt_id']),dict(r,**{k:v for k,v in years.get(r['doitt_id'],{}).items() if k!='doitt_id'}))
    distant=set()
    for area in ['Queens','Brooklyn']:
        for suffix in ['','Near']:
            for r in load(CACHE/(area+suffix+'Structures.json')):
                distant.add(int(r['doitt_id']))
                records[int(r['doitt_id'])]=r
    rings=[]
    for key,r in sorted(records.items()):
        for poly in r['the_geom']['coordinates']:
            ring=project(poly[0][:-1])
            if len(ring)<3: continue
            rings.append((key,ring,ring.mean(axis=0),float(r['height_roof'])*.3048,
                          int(float(r.get('construction_year') or 0)),float(r.get('ground_elevation') or 0)*.3048))
    centres=np.array([r[2] for r in rings])
    ground=np.array([r[5] for r in rings])
    heights=np.zeros(len(s))
    for j in range(0,len(s),20):
        if water_start+120<s[j]<water_end-120: continue
        d2=np.sum((centres-xy[j])**2,axis=1)
        heights[j]=np.median(ground[np.argpartition(d2,12)[:12]])
    heights=np.interp(s,s[::20],heights[::20],period=length)
    deck=np.frombuffer(OUT.with_name('fdr.bytes').read_bytes(),'<f4',offset=12)[1::2]+6.53
    blend=np.clip(np.minimum(s-water_start,water_end-s)/120,0,1)
    heights=heights*(1-blend)+blend*np.interp(s,[from_fdr(i*4) for i in range(len(deck)) if i*4<21400],deck[:5350])
    heights=smooth(heights,32)
    print('elevation',heights.min(),heights.max(),'max grade',np.max(np.abs(np.diff(heights)))/2)
    # Reject any footprint whose edges meet the swept road, including
    # buildings on the inside of rounded turns.
    def clear(ring,i):
        radius=int(np.max(np.linalg.norm(ring-xy[i],axis=1))/2)+22
        local=xy[np.arange(i-radius,i+radius+1,2)%len(s)]
        if np.min(np.linalg.norm(ring[:,None,:]-local[None,:,:],axis=2))<17.7: return False
        for a,b in zip(ring,np.roll(ring,-1,axis=0)):
            v=b-a
            t=np.clip((local-a)@v/max(.001,v@v),0,1)
            if np.min(np.sum((a+t[:,None]*v-local)**2,axis=1))<17.7**2: return False
        return True
    old={key for key,d,r in park}
    skip=[key for key,d,r in park if (d<250 or d>park_end-250) and abs(r[:,0]).min()<100 and not clear(r,round(d/2))]
    result=[]
    for k,(key,r,centre,h,year,base) in enumerate(rings):
        if key in old or h<3: continue
        delta=xy[::10]-centre
        d2=delta[:,0]**2+delta[:,1]**2
        j=d2.argmin()
        reach=1600 if key in distant else 620 if h>=85 else 175
        if d2[j]>reach**2: continue
        ii=np.arange(j*10-10,j*10+11)%len(s)
        i=ii[np.argmin(np.sum((xy[ii]-centre)**2,axis=1))]
        if 120<s[i]<park_end-110:continue
        if d2[j]<150**2 and not clear(r,i):continue
        if water_start<s[i]<water_end: base=1.1
        else: base=heights[i]-.55
        result.append((int(s[i]),key,h,year,float(base),r))
    result.sort(key=lambda r:r[0])
    print('footprints',len(result),'excluded park',len(skip),'stops',len(junctions),'water',water_start,water_end)
    with OUT.with_name('manhattan_loop.bytes').open('wb') as f:
        def put(fmt,*values): f.write(struct.pack('<'+fmt,*values))
        put('4sifff',b'MNY1',len(s),water_start,water_end,fdr_start)
        f.write(np.column_stack((xy[:,0],heights,xy[:,1])).astype('<f4').tobytes())
        for items in [junctions,skip]:
            put('i',len(items))
            for value in items:put('i',int(value))
        put('i',len(result))
        for d,key,h,year,base,r in result:
            put('iifHfH',d,key,h,year,base,len(r))
            f.write(r.astype('<f4').tobytes())
        put('i',len(labels))
        for d,name in labels:
            b=name.encode()
            put('fB',float(d),len(b))
            f.write(b)
        put('i',len(deck))
        for i in range(len(deck)):put('f',from_fdr(i*4))

if __name__=='__main__':
    bake()

