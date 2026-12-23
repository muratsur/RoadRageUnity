"""Run after bake_manhattan_loop.py and bake_east_river.py. Use --fetch for OSM.
NYC Open Data building footprints and borough outlines, OSM contributors (ODbL).
Coordinates use the Park Avenue survey and metre units, as in bake_manhattan_loop.
"""
from pathlib import Path
import json,struct,re,sys
import numpy as np
cache=Path("Logs")
routes=Path("Assets/Resources/Biomes/Routes")
def load(name): return json.loads((cache/name).read_bytes())
def point(w): return np.array([[p['lon'],p['lat']] for p in w['geometry']])
def endpoints(i):
    def ends(name):
        return {tuple(v) for r in roads if r['full_street_name'].split()==name.split()
                for line in r['the_geom']['coordinates'] for v in (line[0],line[-1])}
    return np.mean(list(ends('PARK AVE') & ends(f'E {i} ST')),axis=0)
roads=load("ParkRoads.json")
origin=endpoints(46)
scale=np.array([84450.,111050.])
up=(endpoints(96)-origin)*scale
scale*=4047.435/np.linalg.norm(up)
up/=np.linalg.norm(up)
def project(p):
    return ((np.asarray(p)[...,:2]-origin)*scale) @ np.array([[up[1],up[0]],[-up[0],up[1]]])

if '--fetch' in sys.argv:
    from urllib.request import Request,urlopen
    from urllib.parse import urlencode
    queries={"HudsonNJ":"""way[building](40.701,-74.053,40.736,-74.024);
    way[building](40.736,-74.037,40.765,-74.011);way[building](40.765,-74.024,40.787,-73.999);
    way[natural=coastline](40.692,-74.057,40.79,-73.999);way[man_made=pier](40.692,-74.057,40.79,-73.999);""",
    "HarborDetails":"""way["building:part"][height](40.70,-74.050,40.765,-74.011);
    way["building:part"]["building:levels"](40.70,-74.05,40.765,-74.011);
    way[man_made=pier](40.68,-74.014,40.762,-73.945);"""}
    for name,q in queries.items():
        url='https://overpass.private.coffee/api/interpreter?'+urlencode({'data':'[out:json][timeout:90];('+q+');out geom;'})
        data=urlopen(Request(url,headers={'User-Agent':'RoadRageUnityWaterfrontMapBake/1.0'}),timeout=110).read()
        assert json.loads(data)['elements']
        (cache/(name+'.json')).write_bytes(data)
nj=load("HudsonNJ.json")["elements"]
detail=load("HarborDetails.json")["elements"]
west=[project(point(w)) for w in nj if w["tags"].get("natural")=="coastline"]
east=[project(max(b['geometry']['coordinates'],key=lambda p:len(p[0]))[0]) for b in load('NYCBoroughs.geojson')['features'] if b['properties']['boroname'] in ('Brooklyn','Queens')]

zgrid=np.arange(-8500,4025,25)
def shoreline(lines,side):
    # Limit the Hudson search to the western mainland, avoiding islands and Manhattan piers.
    bounds=np.interp(zgrid,[-8500,-7000,-4000,-2000,0,4000],[-1350,-1300,-2100,-2600,-3000,-2700])
    coast=[]
    for i,z in enumerate(zgrid):
        cuts=[]
        for line in lines:
            x,y=line.T
            j=np.flatnonzero((y[:-1]>z)!=(y[1:]>z))
            cuts.extend(x[j]+(z-y[j])*(x[j+1]-x[j])/(y[j+1]-y[j]))
        if side<0: cuts=[v for v in cuts if v<bounds[i]]
        coast.append(min((v*side for v in cuts),default=np.nan)*side)
    ok=np.isfinite(coast)
    values=np.interp(zgrid,zgrid[ok],np.asarray(coast)[ok])
    return np.median(np.lib.stride_tricks.sliding_window_view(np.pad(values,3,mode='edge'),7),axis=1)
banks={1:shoreline(east,1),-1:shoreline(west,-1)}
tiles={(s,int(z)):[] for s in banks for z in zgrid[:-1:20]}
def add(s,key,h,ring):
    if len(ring)<3:return
    x,z=ring.mean(0)
    t=(s,int(z//500)*500)
    if t not in tiles:return
    depth=s*(x-np.interp(z,zgrid,banks[s]))
    if h==0:
        if abs(depth)>280:return
    elif depth < -135 or depth> (2250 if h>=65 else 1100 if h>=30 else 460):return
    # Simplify outlines at skyline scale, retaining concave silhouettes.
    if len(ring)>8:
        a=ring-np.roll(ring,1,axis=0)
        b=np.roll(ring,-1,axis=0)-np.roll(ring,1,axis=0)
        simple=ring[abs(a[:,0]*b[:,1]-a[:,1]*b[:,0])>1.2*np.linalg.norm(b,axis=1)]
        if len(simple)>=3:ring=simple
    # A simplified footprint may straddle a tile boundary. Its original
    # centroid owns the whole ring, so it can never be built twice.
    assert np.isfinite(ring).all() and 3<=len(ring)<=65535
    assert ring[:,1].min()<t[1]+500 and ring[:,1].max()>=t[1]
    assert 0<=h<=350
    tiles[t].append((key,h,ring))
for borough in ['Queens','Brooklyn']:
    records={int(r['doitt_id']):r for suffix in ('','Near') for r in load(borough+suffix+'Structures.json')}
    for key,r in records.items():
        for poly in r['the_geom']['coordinates']:
            add(1,key,float(r['height_roof'])*.3048,project(poly[0][:-1]))
def number(v):
    m=re.match(r'[0-9.]+',v)
    return float(m[0]) if m else 0
for w in nj+detail:
    tags=w['tags']
    if w['nodes'][0]!=w['nodes'][-1]: continue
    ring=project(point(w)[:-1])
    x,z=ring.mean(0)
    key=-1-w['id']%2100000000
    if tags.get('man_made')=='pier':
        add(1 if x>0 else -1,key,0,ring)
        continue
    if x>-1350 or not ('building' in tags or 'building:part' in tags):continue
    area=abs(np.sum(ring[:,0]*np.roll(ring[:,1],1)-ring[:,1]*np.roll(ring[:,0],1)))*.5
    h=number(tags.get('height',''))
    if 'ft' in tags.get('height','') or "'" in tags.get('height',''):h*=.3048
    if h<=0:h=number(tags.get('building:levels',''))*3.3
    if 'building:part' in tags and h<28:continue
    if h<=0:
        if area<230:continue
        h=9+abs(key)%8 if area<650 or tags['building'] in ('warehouse','industrial','retail') else 17+abs(key)%19
    if h>=8 and area>65:add(-1,key,min(h,350),ring)
for side,bank in banks.items():
    assert np.isfinite(bank).all() and min(bank*side)>500
    assert sum(len(items) for (s,z),items in tiles.items() if s==side)>100
with (routes/'ny_harbor.bytes').open('wb') as f:
    def put(fmt,*args):f.write(struct.pack('<'+fmt,*args))
    put('4si',b'NYH1',len(tiles))
    for (s,z),items in tiles.items():
        put('iii',s,z,len(items))
        i=(z-zgrid[0])//25
        f.write(banks[s][i:i+21].astype('<f4').tobytes())
        for key,h,ring in items:
            put('ifH',key,h,len(ring))
            f.write(ring.astype('<f4').tobytes())
for s in banks:
    rows=[h for (side,z),items in tiles.items() if side==s for _,h,_ in items]
    print(s,'buildings',sum(h>0 for h in rows),'piers',rows.count(0),'tallest',max(rows),'over 100m',sum(h>100 for h in rows))

