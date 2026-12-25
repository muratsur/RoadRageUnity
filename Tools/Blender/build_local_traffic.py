"""Bake local civilian vehicle meshes and destination boards. Python 3 + Pillow."""
import build_response_chassis as g
from build_response_chassis import (box,beam,plate,face,black,glass,white,amber,red,
    chrome,steel,dark,lamp,trim,blue,label,rear)
from collections import defaultdict
from PIL import Image, ImageDraw, ImageFont
import uuid

g.OUT=g.OUT.parent/'Traffic'
g.OUT.mkdir(exist_ok=True)
# region, hood length, cab roof, wheel radius, bus length, bus roof, destination, freight company
routes=[
 ('wald',.18,2.81,.493,11.65,3.04,'R 41   WALDBAHNHOF','WALD   LOGISTIK'),
 ('mesa',1.62,2.48,.52,10.38,3.11,'SCHOOL BUS','MESA   FREIGHT'),
 ('island',.31,3.08,.56,12.3,3.61,'55   REYKJAVÍK','ÍS   FLUTNINGAR'),
 ('summit',1.18,2.54,.505,8.14,2.95,'S 2   SKI LODGE','ALPINE   PARCEL')]
def board(name,text,bg,fg):
    img=Image.new('RGB',(512,80),bg)
    d=ImageDraw.Draw(img)
    for size in range(60,18,-1):
        font=ImageFont.truetype('arialbd.ttf',size)
        if d.textlength(text,font=font)<490:break
    d.text((256,38),text,font=font,anchor='mm',fill=fg)
    img.save(g.OUT/(name+'.png'))
    meta=g.OUT/(name+'.png.meta')
    if not meta.exists():
        template=(g.OUT.parent/'Police/Fleet_wald_1.png.meta').read_text().splitlines()
        template[1]='guid: '+uuid.uuid4().hex
        meta.write_text('\n'.join(template)+'\n')

def bus():
    # Front-engine school and ski buses use a separate nose and cab.
    end=L-.09
    if g.usa:
        end=L-hood-1.71
        g.cab(end-.04,1.08,roof-.351,hood,.38,emergency=False)
    a=-L+.08
    mid=(end+a)/2
    span=end-a
    bottom=2*r+.036
    belt=1.84 if i==2 else 1.39
    box(trim,0,(roof+bottom)/2,mid,2*w,roof-bottom,span,.148)
    box(white if i!=1 else trim,0,roof-.022,mid,2*w-.18,.13,span-.23,.06)
    for s in (-1,1):
        box(black,s*(w+.003),(belt+roof-.24)/2,mid,.021,roof-.24-belt,span-.29)
        count=[8,9,8,5][i]
        step=(span-.37)/count
        for k in range(count):
            z=a+.185+(k+.5)*step
            door=s>0 and (k==count-1 or (i==0 and k==3))
            y=bottom if door else belt
            n=2 if door else 1
            for j in range(n):
                x=s*(w+.027)
                p=z+step*((j+.5)/n-.5)
                box(glass,x,(y+roof-.24)/2,p,.023,roof-.32-y,step/n-.071)
                if door:
                    box(black,x,bottom-.165,p,.054,.37,step/n-.03)
                    box(steel,x*1.018,1.47,p,.022,.03,step/n-.06)
                elif i in (0,1):
                    box(black,x*1.012,roof-.6,p,.018,.036,step-.045)
            if i==2:
                box(steel,s*(w+.01),1.39,z,.025,.61,step-.028,.009)
                box(black,s*(w+.025),1.55,z,.018,.049,.158)
        for y in (belt-.074,bottom+.044):
            box(black if i==1 else blue,s*(w+.017),y,mid,.022,.073,span-.31)
        for j in range(5):
            box(amber,s*(w+.034),bottom+.047,a+.24+j*(span-.48)/4,.024,.049,.112)
        if not g.usa:
            beam(g.detachable(black,g.mirror(s)),(s*w,roof-.36,end-.2),(s*(w+.097),roof-.36,end+.31),.028)
            box(g.detachable(black,g.mirror(s)),s*(w+.097),roof-.562,end+.31,.132,.46,.153,.04)
            box(g.low_beam,s*.852,bottom+.126,end,.366,.145,.082,.038)
            box(g.indicator(s),s*1.075,bottom+.126,end-.014,.075,.137,.112,.029)
    if not g.usa:
        box(black,0,(roof+1.22)/2,end,2*w-.232,roof-1.43,.089,.041)
        box(glass,0,(roof+.887)/2,end+.05,2*w-.315,roof-1.914,.033)
        for s in (-1,1):
            beam(black,(s*.87,1.32,end+.083),(s*.11,1.449,end+.083),.017)
        box(g.detachable(black,1),0,.672,end-.019,2*w-.048,.212,.215,.067)
        box(g.detachable(white,1),0,.695,end+.099,.486,.116,.021)
    else:
        box(trim,0,roof-.239,end+.654,2*w-.15,.452,1.42,.091)
        for s in (-1,1):
            for j in range(2):
                beam(red if j else amber,(s*(.89+.13*j),roof-.234,end+1.343),
                     (s*(.89+.13*j),roof-.234,end+1.384),.058)
    z=end+(1.372 if g.usa else .049)
    face(label,[(.79,roof-.37,z),(-.79,roof-.37,z),(-.79,roof-.122,z),(.79,roof-.122,z)],(0,0,1),[(0,0),(1,0),(1,1),(0,1)])
    box(black,0,roof-.86,a,1.97,1.09,.06,.027)
    box(glass,0,roof-.96,a-.039,1.84,.767,.024)
    plate(label,(0,roof-.459,a-.047),1.46,.222)
    for j in range(5):box(dark,0,1.125+j*.061,a-.021,1.36,.035,.059)
    if i==3:
        # Ski carrier
        for j in range(7):
            box(blue if j%2 else dark,(j-3)*.121,1.55,a-.16,.094,1.77,.047,.019)
        for y in (.73,1.91):box(steel,0,y,a-.139,1.04,.092,.31)
    elif i!=1:
        box(white,0,roof+.131,mid-.68,1.68,.229,2.73,.107)
        for j in range(12):box(dark,0,roof+.249,mid-1.42+j*.126,1.16,.026,.068)

def goods(kind):
    small=kind=='utility'
    hoodlen=[.74,1.24,.94,1.05][i] if small else hood
    cablen=hoodlen+(2.13 if small and i!=0 else 1.78)
    b=L-cablen-.076
    a=-L+.088
    span=b-a
    mid=(a+b)/2
    y=r*2+.08
    g.cab(b+.052,w-.039,[2.13,1.99,2.26,2.08][i] if small else cabroof,
          hoodlen,.41 if hoodlen>.35 else .189,small and i!=0,False)
    box(dark,0,y,mid,w*2,.154,span,.052)
    if kind=='delivery':
        # Sloped roof fairing follows the height of the freight box.
        high=y+[2.23,2.06,2.47,2.15][i]-.079
        def section(z,h):
            return [(-.927,cabroof-.062,z),(.927,cabroof-.062,z),(.807,h,z),(-.807,h,z)]
        g.loft(trim,[section(b+.066,high),section(b+.532,high-.086),section(b+1.11,cabroof+.044)])
    if kind=='logger':
        for s in (-1,1):
            beam(black,(s*.887,y+.22,b+.01),(s*.887,cabroof+.295,b+.01),.069,12)
            beam(chrome,(s*.887,cabroof-.332,b+.01),(s*.887,cabroof+.306,b+.01),.074,12)
        for j in range(4):
            beam(dark,((j-1.5)*.322,cabroof+.091,b+.945),((j-1.5)*.322,cabroof+.091,b+1.078),.093)
            beam(lamp,((j-1.5)*.322,cabroof+.091,b+1.078),((j-1.5)*.322,cabroof+.091,b+1.091),.078)
    if kind=='carrier':
        for s in (-1,1):
            box(black,s*.65,cabroof+.027,b+.539,.289,.074,.191,.027)
            beam(amber,(s*.65,cabroof+.06,b+.539),(s*.65,cabroof+.212,b+.539),.108,12)
            box(steel,s*.81,y+.638,b-.141,.115,1.156,.125)
            box(amber,s*.81,y+1.212,b-.14,.172,.114,.162,.025)
    if kind=='tanker':
        g.body=steel if i!=1 else white
        g.tank(a,b,y+1.048,w-.046,.969)
        for s in (-1,1):
            beam(chrome,(s*.541,y+2.126,a+.21),(s*.541,y+2.126,b-.213),.027)
            for j in range(5):
                z=a+.21+j*(span-.423)/4
                beam(steel,(s*.541,y+1.84,z),(s*.541,y+2.126,z),.021)
            box(trim,s*(w-.031),y+1.048,mid,.04,.24,span-.34)
            plate(rear,(s*(w+.002),y+1.048,mid),1.58,.226,s)
        for x in (-.209,.209):box(steel,x,y+.97,a-.064,.036,2.17,.041)
        for j in range(9):box(chrome,0,y+.239*j,a-.074,.45,.034,.031)
    elif kind=='delivery' or (small and i in (0,2)):
        h=([1.35,0,1.62,0] if small else [2.23,2.06,2.47,2.15])[i]
        box(white,0,y+h/2,mid,w*2,h,span,.091)
        for s in (-1,1):
            box(trim,s*(w+.002),y+.188,mid,.026,.197,span-.083)
            if small:
                box(glass,s*(w+.009),y+.821,mid,.033,.577,span-.27)
                box(black,s*(w+.03),y+.821,mid,.03,.59,.046)
            else:
                for j in range(9):
                    box(steel,s*(w+.005),y+h*.54,a+.13+j*(span-.26)/8,.013,h-.25,.019)
                plate(rear,(s*(w+.022),y+h*.59,mid),span*.75,span*.117,s)
            box(steel,s*w*.47,y+h*.498,a,w*.926,h-.19,.051)
            box(chrome,s*.172,y+h*.478,a-.047,.045,h-.31,.058)
            box(dark,s*.214,y+.335,a-.089,.177,.046,.043)
        if i==2:
            box(white,0,y+h+.093,mid,1.36,.238,1.18,.077)
            for j in range(6):box(black,0,y+h+.216,mid-.38+.15*j,.96,.025,.056)
    elif small:
        for s in (-1,1):
            box(trim,s*(w-.073),y+.217,mid,.133,.493,span,.043)
            box(black,s*(w-.073),y+.464,mid,.145,.036,span)
        box(trim,0,y+.219,a,2*w-.086,.482,.084)
        box(black,0,y+.361,a-.054,.274,.056,.032)
        if i==3:box(dark,0,y+.489,mid,2*w-.122,.084,span,.041)
        else:box(steel,0,y+.29,b-.277,1.74,.471,.51,.037)
    else:
        for s in (-1,1):
            box(steel,s*(w-.047),y+.105,mid,.083,.163,span)
            for j in range(8):
                box(amber if j%2 else white,s*w,y,a+.32+j*(span-.64)/7,.026,.068,.33)
            if kind=='carrier':
                for j in range(19):
                    box(steel,s*.737,y+.087,a+.178+j*(span-.36)/18,.522,.031,.077)
                box(dark,s*.73,y+.18,b-.347,.47,.217,.31,.057)
                beam(black,(s*.73,y+.096,b-.74),(s*.73,y+.55,b-.14),.049)
            else:
                for j in range(4):
                    box(trim,s*(w-.048),y+.82,a+.274+j*(span-.548)/3,.081,1.71,.118)
        box(trim,0,y+.753,b-.04,w*1.94,1.52,.073)
        for j in range(7):box(black,0,y+.206+.163*j,b-.086,w*1.6,.067,.026)

if __name__ == '__main__':
    for i,(region,hood,cabroof,radius,length,roof,dest,company) in enumerate(routes):
        board(region+'_route',dest,'#ffb812' if i==1 else '#101516','#100e09' if i==1 else '#ffbd4c')
        board(region+'_company',company,['#0c4742','#8f301a','#145588','#192643'][i],'white')
        for kind in ('bus','delivery','logger','tanker','carrier','utility'):
            g.parts=defaultdict(lambda:([],[]))
            g.usa=i in (1,3)
            g.offroad=i==2 and kind!='bus'
            g.body=trim
            small=kind=='utility'
            r=g.radius=[.369,.392,.458,.398][i] if small else radius
            w=1.001 if small else 1.173
            size=length if kind=='bus' else ([5.47,5.68,5.89,5.97][i] if small else
                 (7.37 if kind=='delivery' else 9.14 if kind=='carrier' else 8.77)+hood*.77+i*.113)
            L=g.L=size/2
            axles=[-L+(1.23 if small else 2.39 if kind=='bus' else 1.47),L-(1.06 if small else 2.12 if kind=='bus' and not g.usa else 1.37)]
            if kind in ('logger','carrier','tanker') or (kind=='bus' and i==2):axles.insert(1,axles[0]+2*r+.217)
            g.frame(size,axles,r,w-.024)
            if kind=='bus':bus()
            else:goods(kind)
            box(g.detachable(black,2),0,r+.094,-L+.066,1.99*w,.226,.158,.047)
            box(g.detachable(white,2),0,r+.114,-L-.021,.424,.128,.019)
            for s in (-1,1):
                for j,m in enumerate((g.stop,g.stop,g.indicator(s),lamp)):
                    box(m,s*(w-.164),r+.268+j*.11,-L+.038,.185,.093,.128,.023)
            g.save(region+'_'+kind)

        # Roof equipment is centred on the passenger car's roof plane.
        g.parts=defaultdict(lambda:([],[]))
        for z in (-.39,.39):
            for x in (-.474,.474):
                box(black,x,-.028,z,.098,.206,.116,.026)
            box(dark,0,.064,z,1.184,.051,.093,.019)
        if i==0:
            def hull(z,b,h):
                return [(x*b,.213+y*h,z) for x,y in [(-1,0),(-.57,-.91),(0,-1),(.57,-.91),(1,0),(.88,.59),(0,.84),(-.88,.59)]]
            g.loft(amber,[hull(z,b,h) for z,b,h in [(-1.537,.033,.048),(-.87,.271,.107),(-.34,.34,.134),(.41,.333,.132),(.98,.211,.095),(1.55,.027,.063)]])
            box(black,0,.315,-.155,.36,.036,.683,.017)
            for z in (-.39,.39):
                for s in (-1,1):beam(black,(s*.417,.086,z),(s*.265,.344,z),.018)
                box(black,0,.347,z,.56,.031,.04)
        elif i==3:
            for j in range(4):
                x=(j-1.5)*.188
                m=red if j<2 else blue
                box(m,x,.111,0,.121,.039,1.77,.014)
                beam(m,(x,.111,.86),(x,.189,.998),.048)
                for z in (-.161,.16):box(black,x,.156,z,.097,.09,.135,.019)
            for z in (-.39,.39):box(steel,0,.14,z,.857,.044,.077)
        else:
            box(black,0,.099,0,1.201,.057,.937,.024)
            for s in (-1,1):
                box(black,s*.58,.173,0,.036,.154,.93)
            if i==2:
                box(dark,-.186,.239,0,.72,.238,.856,.076)
                box(red,.362,.241,0,.299,.235,.626,.043)
                for z in (-.203,.203):box(black,0,.36,z,1.06,.022,.045)
            else:
                for n in range(-2,3):
                    beam(black,(n*.219,.191,.406),(n*.219,.191,.508),.099,14)
                    beam(lamp,(n*.219,.191,.507),(n*.219,.191,.522),.079,14)
        g.save(region+'_rack')

