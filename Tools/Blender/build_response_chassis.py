"""Bake eight original metre-scale, +Z forward response vehicles for Unity.
Run with Python 3, no DCC or external libraries required. Geometry is grouped
by finish. The last two groups are independently switched emergency lamps.
"""
from math import sqrt, pi, cos, sin
from pathlib import Path
from collections import defaultdict
import struct, uuid

OUT=Path(__file__).resolve().parents[2]/"Assets/Resources/Response"
rubber, black, chrome, steel, glass, white, red, amber, lamp, trim, blue, dark, hose, label, rear, flashL, flashR=range(17)
# Road lamp circuits shared with FleetRoadLights. Side is local X, +Z forward.
low_beam, stop, left_turn, right_turn=range(17,21)
def indicator(side):return left_turn if side<0 else right_turn
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def unit(v):
    length=sqrt(dot(v,v))
    return tuple(x/length for x in v)
def add(a,b,t=1):return tuple(x+t*y for x,y in zip(a,b))
def detachable(m,group):
    # Batch the intact parts normally. Negative UV.y on untextured finishes
    # identifies front/rear bumpers (1/2), left/right mirrors (3/4) and grille (5).
    return m+32*group
def mirror(s):return 3 if s<0 else 4
def face(m,pts,out=None,uv=None):
    if m>=32:
        group,m=divmod(m,32)
        assert uv is None and m not in (glass,label,rear)
        uv=[(0,-group)]*len(pts)
    a,b,c=pts[:3]
    n=unit(cross(sub(b,a),sub(c,a)))
    flip=out is not None and dot(n,out)<0
    if flip:n=tuple(-x for x in n)
    if m==glass and uv is None:
        # Panes have a common lower gasket and a separate sun shade band.
        xmin=min(p[0]+p[2] for p in pts)
        ymin=min(p[1] for p in pts)
        width=max(p[0]+p[2] for p in pts)-xmin
        height=max(p[1] for p in pts)-ymin
        uv=[((x+z-xmin)/max(width,.001),(y-ymin)/max(height,.001)) for x,y,z in pts]
    verts,inds=parts[m]
    start=len(verts)
    for i,p in enumerate(pts):
        verts.append((*p,*n,*(uv[i] if uv else (0,0))))
    for i in range(1,len(pts)-1):
        inds.extend((start,start+i+1,start+i) if flip else (start,start+i,start+i+1))
def loft(m,rings):
    # Convex cross sections with matching perimeter stations.
    def mid(r):return tuple(sum(x)/len(r) for x in zip(*r))
    for a,b in zip(rings,rings[1:]):
        centre=mid(a+b)
        for i in range(len(a)):
            q=(a[i-1],a[i],b[i],b[i-1])
            face(m,q,sub(mid(q),centre))
    for a,b in [(rings[0],rings[-1]),(rings[-1],rings[0])]:
        face(m,a,sub(mid(a),mid(b)))
def box(m,x,y,z,w,h,l,bevel=0):
    a,b=w/2,l/2
    e=min(a*.8,b*.8,bevel)
    corners=[(-a,-b),(a,-b),(a,b),(-a,b)] if not e else [
        (-a+e,-b),(a-e,-b),(a,-b+e),(a,b-e),(a-e,b),(-a+e,b),(-a,b-e),(-a,-b+e)]
    loft(m,[[(x+i,y+k*h/2,z+j) for i,j in corners] for k in (-1,1)])
def beam(m,a,b,r,count=8):
    v=unit(sub(b,a))
    u=unit(cross(v,(0,1,0) if abs(v[1])<.8 else (1,0,0)))
    w=cross(v,u)
    loft(m,[[add(add(p,u,r*cos(i*2*pi/count)),w,r*sin(i*2*pi/count)) for i in range(count)] for p in (a,b)])
def plate(m,centre,width,height,side=0):
    x,y,z=centre
    u=(0,0,side) if side else (1,0,0)
    q=[add((x,y+j*height/2,z),u,i*width/2) for i,j in ((-1,-1),(1,-1),(1,1),(-1,1))]
    face(m,q,(side,0,0) if side else (0,0,-1),[(0,0),(1,0),(1,1),(0,1)])
def rolling_wheel(s,z,r,x):
    def circ(mat,offset,radius,depth,cy=r,cz=z,n=24):
        beam(mat,(s*(x+offset-depth),cy,cz),(s*(x+offset),cy,cz),radius,n)
    # Recessed wheel centre, sidewall, rim, bolt circle and tread shoulders.
    circ(rubber,-.026,r,r*.72,n=32)
    circ(rubber,0,r*.91,.08,n=32)
    circ(steel,.012,r*.643,.05)
    circ(black,.021,r*.529,.03)
    circ(chrome,.025,r*.474,.03)
    circ(steel,.061,r*.264,.05)
    circ(chrome,.075,r*.177,.025)
    for i in range(8):
        a=i*pi/4
        circ(black,.031,r*.067,.018,r+r*.39*cos(a),z+r*.39*sin(a),6)
        circ(chrome,.063,r*.029,.022,r+r*.223*cos(a),z+r*.223*sin(a),5)
    if offroad:
        for i in range(20):
            a=i*pi/10
            box(rubber,s*(x-.14),r+(r-.021)*cos(a),z+(r-.021)*sin(a),.246,.044,.044)
def wheel_rig(half_track,r,axles,draw):
    """One hub-local mesh per model. The left wheels face out via a half turn."""
    global parts,rig
    shell=parts
    parts=defaultdict(lambda:([],[]))
    try:
        draw()
        # Single palette lookup keeps each wheel to one material and one draw.
        verts,indices=shell[21]
        for slot,(vs,ids) in parts.items():
            col=(rubber,black,steel,chrome,dark).index(slot)
            start=len(verts)
            verts.extend((x-half_track,y-r,z,nx,ny,nz,(col+.5)/5,.5)
                         for x,y,z,nx,ny,nz,u,v in vs)
            indices.extend(start+j for j in ids)
        rig=(r,half_track,sorted(axles))
    finally:
        parts=shell

def wheel_arch(s,z,r,x):
    # Rolled fender lip and liner.
    for i in range(14):
        def p(k,rad):return (s*(x+.013),r+rad*sin(pi*k/14),z+rad*cos(pi*k/14))
        a,b=p(i,r+.086),p(i+1,r+.086)
        face(black,[p(i,r-.016),p(i+1,r-.016),b,a],(s,0,0))
        beam(black if offroad else steel,a,b,.037,5)
        # Fill the curved shoulder between wheel opening and flat body sill.
        base=r*2+.17
        X=s*(x-.037)
        face(body if z>0 or body==white else steel,
             [(X,a[1],a[2]),(X,b[1],b[2]),(X,base,b[2]),(X,base,a[2])],(s,0,0))
        face(black,[a,b,add(b,(-s*.27,0,0)),add(a,(-s*.27,0,0))],(0,-1,0))
    box(rubber,s*(x-.13),r*.79,z-r-.095,.32,r*.95,.035)
def frame(length,axles,radius,half):
    wheel_rig(half-radius*.36,radius,axles,lambda:rolling_wheel(1,0,radius,half))
    for s in (-1,1):
        box(black,s*.42,radius+.08,0,.149,.243,length-.23)
        for z in axles:wheel_arch(s,z,radius,half)
    for z in axles:
        beam(black,(-half+.14,radius,z),(half-.14,radius,z),.109)
        box(black,0,radius,z,.49,.31,.38,.08)
    box(dark,0,radius+.145,0,1.46,.31,length-.3,.15)
    # Sills end at the wheel cutouts.
    edges=[-L+.22]
    for z in sorted(axles):edges.extend([z-radius-.09,z+radius+.09])
    edges.append(L-.22)
    for s in (-1,1):
        for a,b in zip(edges[::2],edges[1::2]):
            if b-a<.1:continue
            box(steel,s*(half-.18),1.51*radius,(a+b)/2,.31,radius*1.19,b-a,.05)
            box(black,s*(half-.014),radius*1.32,(a+b)/2,.02,.042,b-a)
            box(chrome,s*(half+.01),radius*1.03,(a+b)/2,.11,.056,b-a)
            box(amber,s*(half+.024),radius*1.64,b-.084,.025,.074,.119)
def lightbar(y,z,w):
    box(black,0,y+.048,z,1.7*w,.094,.29,.047)
    box(steel,0,y+.112,z,1.63*w,.084,.238,.044)
    for s in (-1,1):
        box(blue if not usa or s>0 else red,s*.543*w,y+.135,z,w*.534,.128,.27,.035)
        for i in range(4):
            box(flashL if s<0 else flashR,s*w*(.342+i*.132),y+.149,z,w*.115,.116,.288,.018)
        box(chrome,s*.543*w,y+.208,z,w*.534,.025,.247,.012)
def cab(back,w,roof,hood,slope,crew=False,emergency=True):
    # A chamfered engine compartment blends into a tapered passenger cell.
    f=L-.122
    hoodline=radius*2+.4 if hood>.35 else radius*2+.42
    cowl=f-hood
    top=cowl-slope
    def ring(y,x,z,e):
        return [(-x+.084,y,back),(x-.084,y,back),(x,y,back+.09),(x,y,z-e),
                (x-e,y,z),(-x+e,y,z),(-x,y,z-e),(-x,y,back+.09)]
    loft(body,[ring(2*radius+.016,w-.047,f-.03,.153),ring(hoodline-.125,w,f,.166),
               ring(hoodline,w-.022,f-.055,.17)])
    loft(body,[ring(hoodline-.015,w-.02,cowl,.134),ring(roof-.082,w-.089,top,.115),
               ring(roof,w-.166,top-.09,.095)])
    # Inset windshield on a raked plane, perimeter gasket and dual wipers.
    y0=hoodline+(.142 if crew or hood<.35 else .061)
    y1=roof-.155
    def front(y):return cowl-(y-hoodline)*slope/(roof-.082-hoodline)
    for m,gap,offset in [(black,0,.028),(glass,.039,.037)]:
        low,high=y0+gap,y1-gap
        face(m,[(-w+.147+gap,low,front(low)+offset),(w-.147-gap,low,front(low)+offset),
                (w-.198-gap,high,front(high)+offset),(-w+.198+gap,high,front(high)+offset)],(0,0,1))
    for s in (-1,1):
        beam(black,(s*.35-.32,y0+.084,front(y0+.084)+.052),
             (s*.35+.21,y0+.155,front(y0+.155)+.06),.015)
        a=back+.088
        if crew or hood<.35:
            box(body,s*(w-.035),hoodline+.04,(back+cowl-.24)/2,.036,.16,cowl-back-.395)
            box(black,s*(w-.012),hoodline+.121,(back+cowl-.24)/2,.025,.03,cowl-back-.423)
            box(white if body==red else blue,s*(w+.007),hoodline-.33,(back+cowl)*.5,.019,.047,cowl-back-.08)
        divs=[a,a+(cowl-a)*.44,cowl-.146] if crew else [a,cowl-.146]
        for j,(start,end) in enumerate(zip(divs,divs[1:])):
            for m,gap in ((black,0),(glass,.042)):
                def window(y,z):
                    x=w-.02-(y-hoodline)*.069/(roof-.082-hoodline)+.012+gap*.16
                    return (s*x,y,z)
                rearZ=start+.044+gap
                face(m,[window(y0+gap,rearZ),window(y0+gap,end-.038-gap),
                        window(y1-gap,end-.049-gap-(slope*.94 if j==len(divs)-2 else 0)),
                        window(y1-gap,rearZ)],(s,0,0))
            box(black,s*(w+.005),hoodline-.139,start+.196,.038,.052,.204,.015)
            box(dark,s*(w+.002),hoodline-.215,start+.011,.011,.338,.012)
        beam(detachable(black,mirror(s)),(s*(w-.01),y0+.07,cowl-.29),(s*(w+.134),y0+.173,cowl-.19),.024)
        box(detachable(black,mirror(s)),s*(w+.137),y0+.249,cowl-.21,.138,.29,.168,.041)
        box(detachable(steel,mirror(s)),s*(w+.137),y0+.249,cowl-.297,.114,.23,.015)
        box(trim,s*(w+.004),hoodline-.245,(back+cowl)*.5,.022,.087,cowl-back-.03)
        # Door footboards and mirror reflectors.
        box(steel,s*(w+.015),radius+.015,back+.393,.198,.069,.674,.018)
        box(detachable(indicator(s),mirror(s)),s*(w+.138),y0+.247,cowl-.123,.112,.037,.052)
        box(black,s*(w-.258),hoodline-.157,f-.012,.323,.153,.078,.028)
        box(low_beam,s*(w-.262),hoodline-.142,f+.035,.252,.097,.029)
        box(indicator(s),s*(w-.107),hoodline-.15,f-.016,.069,.107,.131)
        if emergency:box(flashL if s<0 else flashR,s*.32,hoodline-.32,f+.071,.155,.061,.046)
    box(detachable(black,5),0,hoodline-.287,f,.99,.434,.079,.037)
    for j in range(5):
        box(detachable(chrome if usa else steel,5),0,hoodline-.43+j*.079,f+.045,.93,.023,.019)
    box(detachable(steel if usa else black,1),0,radius+.185,L-.076,w*2,.23,.216,.082)
    box(detachable(white,1),0,radius+.181,L+.037,.448,.11,.014)
    if hood>.35:
        for s in (-1,1):
            box(body,s*.49,hoodline+.012,(cowl+f)/2,.083,.038,hood-.17,.026)
    if offroad:
        for s in (-1,1):
            beam(detachable(black,1),(s*.48,.441,L+.076),(s*.48,hoodline-.025,L+.091),.057)
        for y in (.738,hoodline-.08):beam(detachable(black,1),(-.52,y,L+.082),(.52,y,L+.082),.047)
    if hood<.35:
        box(black,0,roof-.106,top+.054,2*w-.297,.077,.167,.021)
        for j in range(-2,3):box(amber,j*.332,roof-.048,top+.127,.098,.046,.047)
    else:
        for j in range(-7,8):
            box(black,j*.057,hoodline+.009,cowl+.097,.024,.018,.127)
    for s in (-1,1):
        box(black,s*(w-.228),roof+.011,(back+top)/2,.035,.026,top-back-.188)
    if emergency:lightbar(roof,top-.274,w)

def rear_end(w,top,depth):
    z=-L+.092
    box(detachable(black,2),0,.537,-L+.074,w*1.95,.22,.19,.052)
    box(detachable(steel,2),0,.669,-L+.056,1.48,.049,.23)
    box(detachable(white,2),0,.533,-L-.029,.41,.111,.018)
    for s in (-1,1):
        box(black,s*(w-.137),1.008,z,.177,.539,.098)
        for i,m in enumerate((stop,lamp,indicator(s),stop)):
            box(m,s*(w-.137),.834+i*.122,z-.057,.136,.099,.047)
        box(flashL if s<0 else flashR,s*(w-.188),top-.182,z-.021,.243,.128,.084)
    if body==red:
        # Carry the upper beacons and fleet panel on the rear equipment frame.
        box(red,0,top-.415,-L+depth+.095,w*1.53,.419,.18,.025)
        for s in (-1,1):
            box(red,s*(w-.188),(top+.74)*.5,-L+.215,.267,top-.74,.258,.038)
            box(black,s*(w-.188),top-.182,-L+.089,.251,.15,.045)
    plate(rear,(0,top-.415,-L+depth),w*1.49,.391)
def medical(w,top,end,integral=False):
    z=-L+.14
    mid=(z+end)/2
    size=end-z
    low=2*radius+.027
    box(white,0,(top+low)/2,mid,w*2,top-low,size,.123)
    box(white,0,top+.041,mid,w*2-.156,.117,size-.16,.136)
    box(steel,0,low+.029,mid,2*w+.018,.078,size-.153,.032)
    if integral:
        # Raised aerodynamic brow over the van's original cab roof.
        def section(z,x,y):
            return [(-x,top-.58,z),(x,top-.58,z),(x,y,z),(-x,y,z)]
        loft(white,[section(end-.12,w-.047,top+.04),section(end+.65,w-.135,top-.07),
                    section(end+1.092,w-.194,top-.44)])
    for s in (-1,1):
        x=s*(w+.01)
        box(black,s*.374,1.62,z-.023,.711,1.777,.044,.012)
        box(white,s*.374,1.62,z-.049,.68,1.745,.02)
        box(glass,s*.374,1.89,z-.068,.547,.441,.034,.014)
        box(trim,s*.374,1.362,z-.069,.676,.223,.041)
        box(black,s*.087,1.54,z-.089,.064,.176,.051)
        for y in (low+.103,top-.164):
            box(trim,x,y,mid,.026,.119,size-.168)
        box(red if not usa else blue,x,low+.237,mid,.027,.041,size-.18)
        if integral:
            box(black,x,top-.519,mid,.035,.492,size-.412,.012)
            for k in (-1,1):
                box(glass,s*(w+.034),top-.518,mid+k*(size-.421)/4,.021,.417,(size-.55)/2)
        else:
            for j in range(3):
                box(black,x,low+.419,mid+size*(j-1)/3,.031,.356,size/3-.18)
                box(white,s*(w+.021),low+.419,mid+size*(j-1)/3,.026,.324,size/3-.213)
                box(steel,s*(w+.041),low+.482,mid+size*(j-1)/3,.021,.049,.147)
        for k in (-1,1):
            box(amber,x,top-.16,mid+k*(size/2-.22),.051,.12,.126)
            box(flashL if s<0 else flashR,x,top-.306,mid+k*(size/2-.22),.052,.098,.194)
        y=top-.992 if integral else (top+low)/2+.143
        plate(label,(s*(w+.037),y,mid),size-.412,.43 if integral else .58,s)
    box(steel,0,top+.159,mid,.938,.183,.867,.078)
    for j in range(8):box(black,0,top+.256,mid-.34+j*.093,.766,.02,.038)
    for s in (-1,1):
        for pos in (-.32,-.14,.14,.32):
            box(steel,s*.511,top+.119,mid+size*pos,.084,.045,.13)
        for yy in (1.038,1.593,2.197):
            box(chrome,s*.748,yy,z-.061,.092,.117,.071)
        box(black,s*(w-.142),top-.154,z-.009,.241,.164,.056,.019)
    rear_end(w,top,.042)
def ladders(y,z,l,w,depth):
    for s in (-1,1):
        for yy in (y,y+depth):box(chrome,s*w,yy,z,.068,.072,l)
        n=int(l/.43)
        for j in range(n):
            a=z-l/2+j*l/n
            beam(steel,(s*w,y+depth*(j%2),a),(s*w,y+depth*((j+1)%2),a+l/n),.024,5)
    for k in range(int(l/.292)):
        box(steel,0,y+.016,z-l*.5+.125+k*.292,w*2,.043,.054)
def lockers(a,b,w,top,n):
    bottom=2*radius+.03
    box(body,0,(bottom+top)/2,(a+b)/2,2*w,top-bottom,b-a,.085)
    for s in (-1,1):
        for j in range(n):
            z=a+(b-a)*(j+.5)/n
            size=(b-a)/n-.109
            height=top-bottom-.627
            mid=bottom+.108+height/2
            box(black,s*(w+.005),mid,z,.029,height+.046,size+.044)
            box(steel,s*(w+.026),mid,z,.026,height,size)
            for k in range(1,int(height/.082)):
                box(dark,s*(w+.042),bottom+.108+k*.082,z,.008,.009,size)
            box(chrome,s*(w+.049),bottom+.175,z,.039,.041,size*.81)
        box(trim,s*(w+.012),bottom+.035,(a+b)/2,.035,.077,b-a-.166)
        plate(label,(s*(w+.018),top-.249,(a+b)/2),b-a-.263,.397,s)
        box(steel,s*(w-.04),top+.025,(a+b)/2,.125,.053,b-a-.133)
        for k in range(n+1):
            loc=a+.062+k*(b-a-.124)/n
            box(chrome,s*(w+.014),top-.266,loc,.024,.382,.027)
            box(amber,s*(w+.023),bottom+.035,loc,.027,.06,.079)
def pump(z,w):
    # Exposed pressure gauges, outlet handwheels, couplings and capped inlets.
    box(dark,0,1.492,z,1.56,1.259,.18,.035)
    for j in range(5):
        x=(j-2)*.269
        beam(chrome,(x,1.881,z-.144),(x,1.881,z-.083),.094,14)
        beam(white,(x,1.881,z-.157),(x,1.881,z-.145),.075,14)
        beam(black,(x,1.881,z-.16),(x+.046,1.93,z-.16),.007,4)
        box(red if j%2 else blue,x,1.659,z-.116,.152,.047,.088)
    for x in (-.544,0,.544):
        beam(steel,(x,1.277,z-.277),(x,1.277,z),.173,14)
        beam(chrome,(x,1.277,z-.289),(x,1.277,z-.258),.195,14)
        beam(black,(x,1.277,z-.294),(x,1.277,z-.288),.143,14)
        beam(red,(x,1.277,z-.309),(x,1.277,z-.293),.087,10)
def tank(a,b,y,w,h):
    def oval(z,scale):
        return [(scale*w*cos(pi*j/16),y+scale*h*sin(pi*j/16),z) for j in range(32)]
    loft(body,[oval(a,.84),oval(a+.117,1),oval(b-.134,1),oval(b,.84)])
    for k in (.16,.47,.83):
        z=a+(b-a)*k
        loft(chrome,[oval(z,1.008),oval(z+.073,1.008)])
    beam(steel,(0,y+h-.047,(a+b)/2),(0,y+h+.097,(a+b)/2),.334,20)
def reel(z,y,r):
    for s in (-1,1):
        beam(steel,(s*.693,y,z),(s*.736,y,z),r+.054,22)
    for j in range(22):
        x=-.68+j*.062
        beam(hose,(x,y,z),(x+.056,y,z),r,18)
def build(region,fire):
    global parts,body,usa,offroad,L,radius
    parts=defaultdict(lambda:([],[]))
    usa=region in ('mesa','summit')
    offroad=region=='island' or region=='mesa' and fire
    body=red if fire else white
    # Length, axle stations from midpoint, rolling radius, outside tyre plane.
    length,axles,radius,tread=specs[region,fire]
    L=length/2
    frame(length,axles,radius,tread)
    if not fire:
        if region=='wald':
            cab(.43,1.01,2.32,.748,.606)
            medical(1.014,2.79,.53,True)
        if region=='mesa':
            cab(.59,1.047,2.17,1.29,.49)
            medical(1.182,2.984,.515)
            for s in (-1,1):
                box(chrome,s*1.029,.534,1.204,.208,.088,1.273,.043)
                box(red,s*1.187,2.574,-1.381,.028,.107,3.21)
            box(white,0,2.511,.77,2.137,.68,.64,.105)
        if region=='island':
            cab(.35,1.02,2.386,1.01,.43)
            medical(1.103,2.725,.259)
            for s in (-1,1):
                box(black,s*.898,2.876,-1.31,.087,.172,2.884)
                for j in range(4):
                    box(trim,s*.898,2.947,-2.427+j*.761,.112,.063,.291)
            beam(black,(-1.04,1.405,1.872),(-1.04,2.524,1.43),.072)
            box(black,-1.04,2.549,1.43,.177,.132,.228,.051)
            for x in (-.36,0,.36):beam(lamp,(x,1.14,L+.07),(x,1.14,L+.139),.109,12)
        if region=='summit':
            cab(.002,1.042,2.465,.77,.49,True)
            medical(1.157,3.054,-.039)
            for s in (-1,1):
                box(blue,s*1.16,2.631,-1.542,.022,.121,2.853)
                box(steel,s*.78,3.194,-1.541,.182,.207,2.893,.04)
            box(white,0,2.797,.315,2.137,.561,.882,.126)
    elif region=='wald':
        cab(.827,1.182,2.909,.093,.173,True)
        lockers(-L+.145,.772,1.193,2.992,3)
        ladders(3.126,-.477,5.88,.367,.129)
        for s in (-1,1):
            box(steel,s*.818,3.142,-1.437,.523,.291,3.89,.043)
            box(red,s*.818,3.292,-1.437,.532,.051,3.923)
        rear_end(1.193,2.99,.127)
        pump(-L+.219,1)
    elif region=='mesa':
        cab(.144,1.089,2.558,1.123,.49,True)
        lockers(-L+.277,.083,1.127,2.065,3)
        tank(-2.047,-.063,2.29,1.004,.634)
        reel(-2.73,2.513,.391)
        for s in (-1,1):
            for j in range(3):beam(hose,(s*1.024,2.201+j*.093,-2.17),(s*1.024,2.201+j*.093,-.094),.043)
            box(black,s*.964,2.227,-3.03,.109,.54,.108)
        rear_end(1.133,2.414,.143)
        pump(-L+.263,1)
    elif region=='island':
        cab(1.63,1.154,3.112,.192,.253)
        lockers(-L+.196,1.562,1.178,1.984,4)
        tank(-3.39,1.46,2.38,1.167,.876)
        for s in (-1,1):
            for j in range(2):
                beam(black,(s*1.132,2.17+j*.154,-3.272),(s*1.132,2.17+j*.154,1.244),.064)
            beam(chrome,(s*.79,3.246,-3.19),(s*.79,3.246,1.181),.043)
            for k in range(5):
                box(steel,s*.79,3.096,-3.166+k*1.08,.059,.354,.064)
        rear_end(1.158,2.474,.165)
        pump(-L+.249,1)
        reel(-3.68,2.546,.279)
    else:
        cab(1.068,1.192,2.713,.188,.205,True)
        lockers(-L+.221,1.004,1.208,2.373,4)
        beam(steel,(0,2.318,-2.99),(0,2.938,-2.99),.861,24)
        box(black,0,2.786,.596,1.111,.84,.186)
        ladders(3.063,.164,8.45,.568,.54)
        ladders(3.235,.463,7.54,.36,.21)
        for s in (-1,1):
            box(steel,s*.942,2.534,-.64,.429,.302,2.853,.046)
            box(trim,s*1.187,.647,-.552,.136,.18,1.042)
        rear_end(1.203,2.405,.181)
        pump(-L+.267,1)
    save(region+('_fire' if fire else '_ambulance'))

# Explicit axle plans, independent of the civilian and legacy emergency prefabs.
specs={
    ('wald',False):(6.17,[-1.91,2.071],.374,.989),
    ('mesa',False):(7.08,[-2.12,2.522],.432,1.083),
    ('island',False):(6.06,[-1.824,2.016],.51,1.133),
    ('summit',False):(6.72,[-1.966,2.42],.443,1.082),
    ('wald',True):(7.55,[-2.148,2.398],.511,1.151),
    ('mesa',True):(7.23,[-2.066,2.59],.535,1.128),
    ('island',True):(8.21,[-2.891,-1.539,2.79],.582,1.201),
    ('summit',True):(9.17,[-3.138,-1.914,3.079],.522,1.173)
}
def save(name):
    dest=OUT/(name+'.bytes')
    with dest.open('wb') as out:
        out.write(struct.pack('<4sI',b'RRF2' if 21 in parts else b'RRF1',len(parts)))
        if 21 in parts:
            r,track,axles=rig
            out.write(struct.pack('<ffi'+'f'*len(axles),r,track,len(axles),*axles))
        for material,(vs,indices) in sorted(parts.items()):
            out.write(struct.pack('<iii',material,len(vs),len(indices)))
            for v in vs:out.write(struct.pack('<8f',*v))
            out.write(struct.pack('<%di'%len(indices),*indices))
    print(name,sum(len(i)//3 for v,i in parts.values()),'triangles')
    meta=Path(str(dest)+'.meta')
    if not meta.exists():
        meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextScriptImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
if __name__=='__main__':
    OUT.mkdir(exist_ok=True,parents=True)
    for key in specs:build(*key)

