"""US 550 game route. Run from repo root with Python, numpy, rasterio, Pillow.
Geometry (c) OpenStreetMap contributors, ODbL, routed by OSRM.
Terrain Copernicus DEM GLO-30. See US550.md for attribution and transformations.
"""
import json, struct, uuid, urllib.request
from pathlib import Path
import numpy as np
import rasterio
from rasterio.merge import merge
import build_b500_road as road


cache=Path("Logs/Colorado")
cache.mkdir(parents=True,exist_ok=True)
out=Path("Assets/StreamingAssets/Colorado")
out.mkdir(parents=True,exist_ok=True)
def download(name,url):
    file=cache/name
    if not file.exists():
        urllib.request.urlretrieve(url,file)
    return file

route=download("route.json","https://router.project-osrm.org/route/v1/driving/-107.6716,38.0221;-107.6652,37.8119?overview=full&geometries=geojson")
lon,lat=np.array(json.loads(route.read_text())["routes"][0]["geometry"]["coordinates"]).T
road.STEP=2.
s,e,n,rlat,rlon=road.resample(lat,lon)
tiles=[]
for deg in (37,38):
    key=f"Copernicus_DSM_COG_10_N{deg}_00_W108_00_DEM"
    tiles.append(rasterio.open(download(f"{deg}.tif",f"https://copernicus-dem-30m.s3.amazonaws.com/{key}/{key}.tif")))
dem,affine=merge(tiles)
dem=dem[0]
for tile in tiles:tile.close()
def height(east,north):
    x,y=(~affine)*(lon[0]+east/(111320*np.cos(np.radians(lat.mean()))),lat[0]+north/110540)
    x=np.clip(x-.5,0,dem.shape[1]-1.01)
    y=np.clip(y-.5,0,dem.shape[0]-1.01)
    i,j=x.astype(int),y.astype(int)
    a,b=x-i,y-j
    return (1-b)*((1-a)*dem[j,i]+a*dem[j,i+1])+b*((1-a)*dem[j+1,i]+a*dem[j+1,i+1])

def smooth(v,span):
    return road.smooth(v,span,2)
bearing=np.unwrap(np.arctan2(np.gradient(e),np.gradient(n)))
curves=smooth(np.gradient(bearing)/2,45)
heading=np.zeros_like(s)
for k in range(1,len(s)):
    heading[k]=np.clip(heading[k-1]*.988+2*np.clip(curves[k],-.009,.009),-.57,.57)
heading=smooth(heading,28)*np.minimum(1,np.minimum(s,s[-1]-s)/135)
z=np.cumsum(np.cos(heading)*2)-2
x=np.cumsum(np.sin(heading)*2)
h=smooth(height(e,n),96)
grade=np.clip(np.gradient(h)/2,-.089,.089)*np.minimum(1,np.minimum(s,s[-1]-s)/100)
y=np.cumsum(grade*2)
grid=np.arange(0,z[-1],2.)
def sample(a):return np.interp(grid,z,a)
def asset(name):
    file=out/("us550"+name+".bytes")
    meta=Path(str(file)+".meta")
    if not meta.exists():meta.write_text("fileFormatVersion: 2\nguid: "+uuid.uuid4().hex+"\nDefaultImporter:\n  externalObjects: {}\n")
    return file
asset("").write_bytes(struct.pack("<4sif",b"RRRT",len(grid),2)+np.column_stack((sample(x),sample(y))).astype("<f4").tobytes())
print("survey and game metres",s[-1],grid[-1],"elevation",h.min(),h.max())
# Sample across the real road, attenuating normal changes on tight bends.
theta=smooth(bearing,112)
de,dn=np.sin(theta),np.cos(theta)
csv=cache/"stations.csv"
np.savetxt(csv,np.column_stack((z,e,n,de,dn)),delimiter=",",header="z,e,n,de,dn")
offsets=np.array([0,5,9,14,22,32,50,75,105,155,215,310,450,660,960,1350,1800,2400])
offsets=np.r_[-offsets[:0:-1],offsets]
def across(d):
    return height(sample(e)[:,None]+sample(dn)[:,None]*d,sample(n)[:,None]-sample(de)[:,None]*d)
terrain=across(offsets)-across(np.array([0]))
terrain*=np.minimum(1,np.maximum(0,(np.abs(offsets)-5)/15))
asset("_terrain").write_bytes(struct.pack("<4sifi",b"RRTD",len(grid),2,len(offsets))+offsets.astype("<f4").tobytes()+np.rint(terrain*10).astype("<i2").tobytes())
# Ecological approximation, not a cadastral or vegetation survey.
bands=np.array([0,25,60,120,210,350])
dist=np.r_[-bands-15,bands+15]
alt=across(dist)
slope=np.abs(across(dist+12)-across(dist-12))/24
cover=np.where((alt<3340+48*np.sin(sample(e)[:,None]/118))&(slope<.74),1,2)
cover[(grid<380)|(grid>grid[-1]-550)]=3
asset("_cover").write_bytes(struct.pack("<4siif",b"RRLC",len(grid),len(bands),2)+bands.astype("<f4").tobytes()+cover.astype("u1").tobytes())
points=[(0,"OURAY"),(np.argmin(abs(rlat-37.987)),"UNCOMPAHGRE GORGE"),(np.argmin(abs(rlat-37.932)),"IRONTON"),(np.argmax(h),"RED MOUNTAIN PASS"),(len(z)-1,"SILVERTON")]
asset("_places").write_text("".join(f"{min(grid[-1],z[i]):.0f} {label}\n" for i,label in points))
print(asset("_places").read_text())
# Layered terrain, projected into the last 200 metres of camera depth.
# Store true vertical angle, diffuse light and altitude instead of one horizon silhouette.
rays=288
rings=40
step=96
stations=np.arange(0,grid[-1]+step,step)
radius=np.geomspace(760,15800,rings)[None,:]
phi=(np.arange(rays)*2*np.pi/rays)[:,None]
with asset("_skyline").open("wb") as f:
    f.write(struct.pack("<4sifii",b"CO55",len(stations),step,rays,rings))
    for distance in stations:
        i=min(len(z)-1,np.searchsorted(z,distance))
        look=phi+theta[i]
        east=e[i]+radius*np.sin(look)
        north=n[i]+radius*np.cos(look)
        alt=height(east,north)
        dx=(height(east+45,north)-height(east-45,north))/90
        dz=(height(east,north+45)-height(east,north-45))/90
        shade=(.58+dx*.71-dz*.39)/np.sqrt(1+dx*dx+dz*dz)
        angles=np.arctan2(alt-h[i]-2,radius)
        data=np.zeros((rays,rings,4),"u1")
        data[:,:,:2]=np.rint(angles*19000).astype("<i2").view("u1").reshape(rays,rings,2)
        data[:,:,2]=np.clip((shade+.35)*186,0,255)
        data[:,:,3]=np.clip((alt-1800)/11,0,255)
        f.write(data.tobytes())
print("Baked San Juan mountains",len(stations),rays,rings)

