"""Bake tileable route materials. Units are metres for road width and length."""
from pathlib import Path
import uuid
import re
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2] / "Assets/Resources/Biomes"


def noise(nx, ny=None):
    ny = ny or nx
    knots = rng.standard_normal((ny, nx), dtype=np.float32)
    def weights(count, size):
        f = np.arange(size, dtype=np.float32) * count / size
        i = f.astype(int)
        t = f-i
        return i, (i+1)%count, (t*t*(3-2*t)).astype(np.float32)
    a,b,u = weights(nx,W)
    c,d,v = weights(ny,H)
    strip = knots[:,a]*(1-u)+knots[:,b]*u
    return strip[c]*(1-v[:,None])+strip[d]*v[:,None]


def emit(name, albedo, relief, strength):
    dx = (np.roll(relief,1,1)-np.roll(relief,-1,1))*strength
    dy = (np.roll(relief,-1,0)-np.roll(relief,1,0))*strength
    normal = np.stack((dx,dy,np.ones_like(dx)),2)
    normal /= np.linalg.norm(normal,axis=2,keepdims=True)
    for channel,values in [('D',albedo),('N',127.5*(normal+1))]:
        dest=ROOT/pack/'Textures'/f'T_{name}_{channel}.png'
        data=np.clip(values,0,255).astype(np.uint8)
        Image.fromarray(data).save(dest,compress_level=3)
        meta=Path(str(dest)+'.meta')
        if not meta.exists():
            ext='jpg' if channel=='D' else 'png'
            settings=(ROOT/'ForestRoad/Textures'/f'T_forest_road_{channel}.{ext}.meta').read_text()
            meta.write_text(re.sub(r'^guid: .*','guid: '+uuid.uuid4().hex,settings,flags=re.M))
    print(pack,name,flush=True)


def rgb(base,shade):
    return np.array(base,dtype=np.float32)+shade[...,None]


def material(name):
    global H,W,rng
    rng=np.random.default_rng(sum((i+1)*ord(ch) for i,ch in enumerate(name)))
    W,H=(512,1024) if name.endswith('seal') else (512,512)
    x=np.arange(W,dtype=np.float32)[None,:]/W
    y=np.arange(H,dtype=np.float32)[:,None]/H
    grit=rng.standard_normal((H,W),dtype=np.float32)
    fine=noise(192)+grit*.5
    grain=noise(68)*.51+noise(128)*.49
    field=noise(4)+noise(9)*.6+noise(21)*.36+noise(46)*.24
    if name.endswith('seal'):
        # 4.5 m x 9 m. Two worn wheel paths wander inside each driving lane.
        wear=np.exp(-((abs(x-.5)-.183+noise(2,4)*.007)/.066)**2)
        aggregate=np.clip((fine+.53*grain-.84)*1.7,0,1)
        pores=np.clip(-fine-1,0,1)
        tone=field*3+fine*6+grit*4+aggregate*17-pores*14+noise(71,4)*1.7
        if name=='scoria_seal':
            albedo=rgb([73,75,76],tone+grain*6-wear*8+aggregate*8)
        elif name=='salt_seal':
            salts=np.clip(.18+.14*field+.17*noise(28,3)+.14*grain+.64*(abs(x-.5)**3)-wear*.38,0,1)
            albedo=rgb([88,95,102],tone*.88+salts*49-wear*10)
        elif name=='ochre_seal':
            dust=np.clip(.24+.15*field+.12*noise(21,4)-wear*.18,0,1)
            albedo=rgb([88,84,78],tone+grain*3)+dust[...,None]*[30,19,11]
        else:
            albedo=rgb([79,82,80],tone+grain*4+wear*5-7*np.maximum(0,field-.7))
        emit(name,albedo,(.51*fine+aggregate-pores)*(.99-wear*.27),.108)
    elif name in ('spruce','tar','bleached'):
        ripple=noise(7,3)*.021+noise(26,6)*.003
        grainline=np.sin(np.pi*2*(x*51+ripple*55))
        seams=(np.mod(x*9,1)<.027).astype(np.float32)
        shade=noise(120,5)*8+noise(37,3)*8+grainline*6+fine*3+field*4-32*seams
        base={'spruce':[108,76,49],'tar':[50,41,36],'bleached':[116,111,101]}[name]
        emit(name,rgb(base,shade),shade*.025-1.4*seams,.29)
    elif name=='galvanized':
        emit(name,rgb([143,151,154],fine*7+grain*6+field*4-15*(np.mod(y*12,1)<.05)),noise(2,120)+fine*.5,.072)
    elif name in ('turf','lichen'):
        moss=np.clip(.5+field*.34+grain*.31+fine*.16,0,1)
        base=[53,58,33] if name=='turf' else [71,71,62]
        emit(name,rgb(base,fine*10+grain*8+field*4)+moss[...,None]*[54,66,20],
             grain+fine*.5+field+moss,.18)
    else:
        base={'rhyolite':[111,115,121],'basalt':[62,64,66],'cinder':[69,64,61],
              'shingle':[95,92,87],'gneiss':[103,99,93]}[name]
        veins=np.exp(-np.abs(noise(5,12)+.34*noise(24)+.08*grain)*10)
        stone=field*8+grain*9+fine*10+veins*25
        if name in ('cinder','shingle'):
            stone=fine*13+field*6+grain*14+np.maximum(0,grain-.45)*19
        emit(name,rgb(base,stone),stone*.052,.22)


if __name__=='__main__':
    for pack,names in [('IceStation','salt_seal bleached galvanized rhyolite'),
                       ('Iceland','scoria_seal tar basalt turf cinder shingle'),
                       ('RedCanyon','ochre_seal'),('BlackForest','forest_seal spruce lichen gneiss')]:
        for name in names.split():
            material(name)

