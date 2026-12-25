"""Build six US game routes from OSRM and AWS Terrain Tiles.
Run from project root. Dependencies: numpy, Pillow, mapbox-vector-tile. Caches sources under Logs/USCityData.
"""
from pathlib import Path
import json, struct, time, urllib.request, uuid
import numpy as np
from PIL import Image

import sys, gzip
sys.path.append('Logs/USCityData/libs')
import mapbox_vector_tile
paths = {
    'baltimore': '-76.6018,39.2857;-76.572,39.2868;-76.5482,39.2874',
    'chicago': '-87.6447,41.7796;-87.6152,41.7801;-87.6058,41.7802',
    'philly': '-75.1334,39.9882;-75.1134,39.9968;-75.094,40.0073',
    'detroit': '-83.259,42.4426;-82.973,42.45',
    'camden': '-75.1191,39.944;-75.11955,39.928683;-75.119713,39.922122;-75.120038,39.908355',
    'stlouis': '-90.23031,38.640742;-90.240084,38.61345;-90.245,38.59;-90.248,38.579',
}
cache=Path("Logs/USCityData")
cache.mkdir(parents=True,exist_ok=True)
out=Path("Assets/StreamingAssets/CityRoutes")
out.mkdir(parents=True,exist_ok=True)

def download(name,url):
    file=cache/name
    if not file.exists():
        print(url,flush=True)
        with urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'RoadRageUnity/1.0 (offline city route export)'})) as response:
            file.write_bytes(response.read())
        time.sleep(1)
    return file

def elevations(lon,lat):
    x=(lon+180)/360*2048
    y=(1-np.arcsinh(np.tan(np.radians(lat)))/np.pi)*1024
    h=np.zeros_like(lat)
    for i,j in set(zip(x.astype(int),y.astype(int))):
        tile=download(f"{i}-{j}.png",f"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/11/{i}/{j}.png")
        rgb=np.asarray(Image.open(tile),dtype=float)
        dem=rgb[:,:,0]*256+rgb[:,:,1]+rgb[:,:,2]/256-32768
        mask=(x.astype(int)==i)&(y.astype(int)==j)
        u=np.clip((x[mask]-i)*256-.5,0,254.999)
        v=np.clip((y[mask]-j)*256-.5,0,254.999)
        a,b=u.astype(int),v.astype(int)
        h[mask]=sum(dem[b+dy,a+dx]*abs(1-dx-u+a)*abs(1-dy-v+b) for dx in (0,1) for dy in (0,1))
    return h

def smooth(v,k):
    return np.convolve(np.pad(v,k,'edge'),np.ones(2*k+1)/(2*k+1),mode='valid')

for city,path in paths.items():
    route=json.loads(download(city+".json",f"https://router.project-osrm.org/route/v1/driving/{path}?overview=full&steps=true&geometries=geojson").read_text())['routes'][0]
    points=route['geometry']['coordinates']
    if city in ('stlouis','philly'):
        # Stop before the short detour onto Giles Avenue.
        points=[]
        for leg in route['legs'][:2]:
            for step in leg['steps']:
                if ('Grand Boulevard' if city=='stlouis' else 'Kensington Avenue') in step['name']:
                    points.extend(step['geometry']['coordinates'])
    lon,lat=np.asarray(points).T
    east=(lon-lon[0])*111320*np.cos(np.radians(lat.mean()))
    north=(lat-lat[0])*110540
    dist=np.r_[0,np.cumsum(np.hypot(np.diff(east),np.diff(north)))]
    grid=np.arange(0,dist[-1],2)
    def interp(v):return np.interp(grid,dist,v)
    h=smooth(elevations(interp(lon),interp(lat)),38)
    # Preserve the street's deviation from its overall axis, easing the return seams.
    heading=np.arctan2(east[-1],north[-1])
    x=smooth(interp(east*np.cos(heading)-north*np.sin(heading)),17)
    ease=np.minimum(1,np.minimum(grid,grid[-1]-grid)/70)
    dx=smooth(np.clip(np.gradient(x),-.79,.79),13)*ease
    dy=smooth(np.clip(np.gradient(h),-.078,.078),15)*ease
    baked=np.cumsum(np.column_stack([dx,dy]),axis=0)
    data=struct.pack('<4sif',b'RRRT',len(grid),2)+baked.astype('<f4').tobytes()
    target=out/(city+'.bytes')
    target.write_bytes(data)
    meta=Path(str(target)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nDefaultImporter:\n  externalObjects: {}\n')
    print(city,'length',grid[-1],'rise',round(np.ptp(baked[:,1]),1),'max grade',round(max(abs(dy))*50,1))

    url=json.loads(download('planet-info.txt','https://tiles.openfreemap.org/planet').read_text())['tiles'][0]
    tx=(interp(lon)+180)/360*16384
    ty=(1-np.arcsinh(np.tan(np.radians(interp(lat))))/np.pi)*8192
    scale=40075016*np.cos(np.radians(lat.mean()))/16384
    tiles={(int(x+a/scale),int(y+b/scale)) for x,y in zip(tx[::25],ty[::25]) for a in (-180,180) for b in (-180,180)}
    rows=[]
    for i,j in sorted(tiles):
        buf=download(f'{i}-{j}.pbf',url.format(x=i,y=j,z=14)).read_bytes()
        if buf[:2]==b'\x1f\x8b':buf=gzip.decompress(buf)
        layer=mapbox_vector_tile.decode(buf,default_options={'y_coord_down':True}).get('building',{})
        for feat in layer.get('features',[]):
            geom=feat['geometry']
            for poly in (geom['coordinates'] if geom['type']=='MultiPolygon' else [geom['coordinates']]):
                ring=np.asarray(poly[0][:-1])/layer['extent']
                if not 3<=len(ring)<=36 or np.ptp(ring,axis=0).max()*scale>65:continue
                x,y=ring.mean(axis=0)
                if not (0<=x<1 and 0<=y<1):continue
                a=(x+i-tx[::6])*scale
                b=(y+j-ty[::6])*scale
                k=np.argmin(a*a+b*b)*6
                if k<18 or k>=len(tx)-18:continue
                dx,dy=tx[k+16]-tx[k-16],ty[k+16]-ty[k-16]
                a,b=(ring+[i-tx[k],j-ty[k]]).T*scale/np.hypot(dx,dy)
                across,along=b*dx-a*dy,a*dx+b*dy
                if min(abs(across))<64 or max(abs(across))>170 or abs(along.mean())>9:continue
                high=feat['properties'].get('render_height',0) or 0
                rows.append((grid[k],max(5,min(100,high)),len(ring),*np.column_stack([across,along]).flatten()))
    path=out/(city+'.lots')
    path.write_bytes(b''.join(struct.pack('<ffB'+'f'*(len(row)-3),*row) for row in sorted(rows)))
    meta=Path(str(path)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nDefaultImporter:\n  externalObjects: {}\n')
    print(city,len(rows),'buildings',flush=True)
