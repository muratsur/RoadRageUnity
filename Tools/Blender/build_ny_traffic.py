"""Bake the three New York traffic profiles and their original sign artwork."""
from collections import defaultdict
from math import sin, cos, pi
from pathlib import Path
import uuid
from PIL import Image, ImageDraw, ImageFont
import build_passenger_cars as car
import build_response_chassis as g
from build_response_chassis import box, plate, beam, black, white, blue, trim, steel, dark, label, rear, hose

out=Path(__file__).resolve().parents[2]/'Assets/StreamingAssets/Traffic'
out.mkdir(parents=True,exist_ok=True)
def art(key,slot,bg,rows):
    img=Image.new('RGB',(1024,256),bg)
    d=ImageDraw.Draw(img)
    for text,x,y,size,color in rows:
        font=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',size)
        d.text((x,y),text,font=font,anchor='mm',fill=color)
    if key=='bus' and slot==13:
        for i in range(0,1024,8):d.line((i,0,i,256),'#141312',2)
        for i in range(0,256,8):d.line((0,i,1024,i),'#141312',2)
    if key=='patrol' and slot==13:
        d.polygon([(846,53),(970,53),(951,158),(908,202),(864,158)],'#123477','#edc645',8)
        d.text((909,110),'NY',font=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',48),anchor='mm',fill='#edc645')
    if key=='taxi' and slot==13:
        d.ellipse((384,16,608,240),'#141414')
        d.text((496,128),'T',font=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',193),anchor='mm',fill=bg)
    file=out/f'ny_{key}_{slot}.png'
    img.save(file)
    meta=Path(str(file)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n')
art('bus',13,'#141312',[('M116  CROSSTOWN',512,127,101,'#ffac24')])
art('bus',14,'#092774',[('clean-energy bus',512,88,110,'white'),('E L E C T R I C     •     9434',512,202,58,'#7adaff')])
art('bus',12,'#faeee0',[('EXPLORE THE CITY',512,96,90,'#ce3e29'),('ONE STOP AT A TIME',512,189,58,'#15618b')])
art('taxi',13,'#ffb513',[('NYC',212,126,126,'black'),('5G34',804,129,85,'black')])
art('taxi',14,'#133659',[('NEW YORK',512,124,165,'#ffedaa')])
art('patrol',13,'#edf3f8',[('NYPD',425,130,238,'#134992')])
art('patrol',14,'#edf3f8',[('POLICE   5550',512,123,136,'#134992')])
for name,num in [('taxi','5G34'),('patrol','5550')]:
    art(name,12,'#f5f5df',[('N E W  Y O R K',512,44,67,'#163963'),(num,512,163,172,'#14386d')])
def cockpit():
    # Open window apertures with a bowed windscreen and rolled roof shoulders.
    B,H=car.B,car.H
    def band(t):
        return car.back+(car.aft-car.back)*t,car.cowl+(car.fore-car.cowl)*t,w-.072-(car.inset-.072)*t
    def lift(t,z):
        return (car.belt(z)+.018)*(1-t)+(H-.064)*t
    rings=[]
    for t,dy,narrow in [(.953,0,0),(1,.027,.018),(1,.058,.085),(1,.077,.18)]:
        a,b,x=band(t)
        rings.append([(s*(x-e-narrow),lift(t,z)+dy,z) for s in (-1,1) for z,e in
            [(a+narrow*.38,.118),(a+.093+narrow*.38,.019),(b-.095-narrow*.42,.019),(b-narrow*.42,.118)][::-s]])
    start=len(g.parts[trim][0])
    g.loft(trim,rings)
    car.smooth(trim,start)
    for s in (1,-1):
        def pano(t,u,offset=0):
            a,b,x=band(t)
            z=b if s>0 else a
            return (u*(x-.103),lift(t,z),z+s*(offset+.084*(1-u*u)))
        for k in range(16):
            u=k/8-1
            v=u+.125
            for m,low,high in [(black,0,.052),(g.glass,.052,.91),(black,.91,.966)]:
                g.face(m,[pano(low,u),pano(low,v),pano(high,v),pano(high,u)],(0,1,s),
                    [((j+1)*.5,t) for t,j in [(low,u),(low,v),(high,v),(high,u)]])
        for j in [-1,1]:
            beam(black,pano(0,j),pano(.98,j),.028)
            if s>0:
                beam(black,pano(.065,.42*j-.35,.014),pano(.139,.42*j+.34,.017),.012)
        def side(t,u):
            a,b,x=band(t)
            z=a+.04+u*(b-a-.112)
            return (s*(x+.016*sin(pi*t)),lift(t,z),z)
        div=[0,.48,1] if key=='taxi' else [0,.253,.611,1]
        for a,b in zip(div,div[1:]):
            for m,t0,t1 in [(trim,0,.052),(g.glass,.052,.934),(black,.934,.98)]:
                g.face(m,[side(t0,a),side(t0,b),side(t1,b),side(t1,a)],(s,0,0))
            beam(steel,side(.055,a),side(.055,b),.012)
        for j in div:
            beam(black if 0<j<1 else trim,side(0,j),side(.98,j),.041 if 0<j<1 else .061)
        for z in [-1.19,-.137,.997]:
            beam(dark,(s*(w-.009),.46,z),(s*(w-.007),car.belt(z)-.023,z),.006)
        for z in [-1.026,.04]:
            box(black,s*(w+.004),car.belt(z)-.095,z,.03,.044,.175,.013)
            box(steel,s*(w+.017),car.belt(z)-.094,z,.022,.021,.139,.008)
        beam(black,(s*(w-.103),B,car.cowl-.245),(s*(w+.086),B+.05,car.cowl-.26),.026)
        box(black,s*(w+.077),B+.052,car.cowl-.25,.202,.121,.145,.062)
        box(steel,s*(w+.074),B+.056,car.cowl-.325,.167,.082,.011,.024)
        for z in [-1.19,-.144]:
            box(dark,s*.421,B+.047,z,.494,.412,.175,.07)
            box(black,s*.421,B+.274,z-.028,.258,.177,.133,.059)
    box(black,0,B+.027,car.cowl-.242,1.58,.093,.448,.094)
    for k in range(14):
        def p(i):return (-.415+.16*cos(i*pi/7),B+.117+.131*sin(i*pi/7),.519+.087*sin(i*pi/7))
        beam(black,p(k),p(k+1),.016,5)
    box(dark,0,H-.16,car.fore+.036,.242,.076,.064,.023)

for key,params in {
 'taxi':(5.38,1.986,1.50,.349,-1.54,1.41,.955,-1.78,-1.12,.46,1.31,.215,10,7),
 'patrol':(5.054,2.006,1.813,.396,-1.46,1.4,1.115,-2.36,-2.02,.475,1.365,.144,8,14)
}.items():
    g.parts=defaultdict(lambda:([],[]))
    (length,width,car.H,car.r,car.rear,car.front,car.B,car.back,car.aft,car.fore,car.cowl,car.inset,car.spokes,car.id)=params
    car.rugged=key=='patrol'
    car.L=length/2
    car.w=w=width/2
    car.shell(); cockpit(); car.details()
    L=car.L
    for s in (-1,1):
        x=s*(w-car.inset-.082)
        beam(black,(x,car.H+.008,car.aft+.126),(x,car.H+.008,car.fore-.092),.009)
        beam(steel,(s*(w+.017),.34,-.955),(s*(w+.017),.34,.914),.012)
        box(g.amber,s*(w-.134),car.belt(L)-.119,L+.039,.063,.096,.029,.011)
        for n in range(6):box(steel,s*(.54+n*.052),car.belt(L)-.121,L+.061,.005,.108,.008)
    plate(hose,(0,car.belt(-L)-.239,-L-.039),.355,.15)
    if key=='taxi':
        for s in (-1,1):
            box(steel,s*.694,.716,2.734,.381,.123,.032,.015)
            box(g.amber,s*.853,.717,2.748,.067,.096,.026,.012)
            box(black,s*.274,.339,2.702,.455,.065,.037,.022)
        box(black,0,.399,2.74,.37,.176,.03,.012)
        box(steel,0,.742,2.727,.932,.227,.052,.025)
        box(black,0,.742,2.757,.87,.179,.022,.022)
        for i in range(14):box(dark,-.39+i*.06,.742,2.77,.012,.142,.017)
        box(blue,0,.744,2.788,.122,.054,.019,.012)
        for s in (-1,1):
            for j in range(2):
                x=s*(.613+j*.126)
                beam(steel,(x,.716,2.751),(x,.716,2.767),.05,16)
                beam(g.low_beam,(x,.716,2.765),(x,.716,2.773),.039,16)
            beam(trim,(s*.48,.56,2.728),(s*.891,.569,2.662),.023)
        box(black,0,1.536,-.3,.435,.086,.942,.037)
        box(white,0,1.715,-.3,.32,.31,.90,.048)
        for s in (-1,1):
            plate(label,(s*(w+.01),.635,.07),1.065,.287,s)
            plate(rear,(s*.163,1.71,-.3),.874,.23,s)
            box(black,s*(w+.003),.395,-.04,.023,.026,2.06)
    else:
        for s in (-1,1):
            for y,z,span in [(.971,-.005,4.52),(.474,-.03,2.03)]:
                box(blue,s*(w+.004),y,z,.021,.078,span)
            plate(label,(s*(w+.017),.709,.43),1.11,.31,s)
            plate(rear,(s*(w+.014),.71,-.647),.77,.193,s)
            beam(black,(s*.475,.265,2.616),(s*.475,.96,2.596),.044)
            box(black,s*.49,1.835,.01,.13,.12,.23)
        for s in (-1,1):
            box(black,s*.33,2,0,.68,.105,.275,.034)
            box(g.red,s*.49,2,.121,.27,.084,.084,.02)
            box(white,s*.185,2,.122,.186,.083,.084,.02)
            box(black,s*.59,1.858,-.71,.041,.056,1.71,.016)
        for s in (-1,1):
            box(black,s*.467,.445,2.649,.149,.231,.065,.037)
            box(white,s*.481,.742,2.646,.072,.024,.023)
            box(blue,s*.713,.779,2.592,.192,.021,.029)
        beam(black,(.4,1.831,-1.67),(.408,2.178,-1.747),.008)
        box(black,0,.65,2.62,1.13,.104,.076)
        box(black,0,1.917,0,1.35,.065,.34,.031)
        plate(rear,(0,.92,-car.L-.024),.83,.205)
    y,z=(.399,2.761) if key=='taxi' else (.482,2.609)
    g.face(hose,[(.172,y-.076,z),(-.172,y-.076,z),(-.172,y+.076,z),(.172,y+.076,z)],(0,0,1),[(0,0),(1,0),(1,1),(0,1)])
    g.save('ny_'+key)
g.parts=defaultdict(lambda:([],[]))
g.usa=g.offroad=False
g.body=trim
g.L=6.08
g.radius=.49
g.wheel_rig(1.205-.49*.36,.49,[-3.38,3.59],lambda:g.rolling_wheel(1,0,.49,1.205))
for axle in (-3.38,3.59):
    for side in (-1,1):g.wheel_arch(side,axle,.49,1.205)
    beam(black,(-1,.49,axle),(1,.49,axle),.106)
# Low-floor bus, open saloon, split passenger doors and forward glazing.
# Continuous low aisle. Leave the right-hand thresholds open to the curb.
box(dark,0,.491,0,2.445,.215,11.91,.044)
for side in (-1,1):
    for a,b in ([(-5.98,-1.43),(-.03,4.41),(5.81,5.98)] if side==1 else [(-5.98,5.98)]):
        box(trim,side*.85,1.184,(a+b)/2,.79,.438,b-a,.036)
        box(dark,side*.84,.69,(a+b)/2,.76,.601,b-a)
    for a,b in ([(-5.98,-3.98),(-2.78,-1.43),(-.03,2.99),(4.19,4.41),(5.81,5.98)] if side==1 else [(-5.98,-3.98),(-2.78,2.99),(4.19,5.98)]):
        box(trim,side*1.19,.683,(a+b)/2,.11,.646,b-a,.028)
for z in (-.73,5.11):
    box(steel,1.214,.557,z,.122,.076,1.36)
    box(g.amber,1.253,.601,z,.047,.018,1.36)
box(trim,0,3.038,0,2.491,.347,11.996,.15)
box(black,0,2.828,0,2.492,.155,11.717,.085)
box(black,0,1.421,0,2.5,.085,11.757)
box(trim,0,2.106,-5.86,2.446,1.755,.271,.1)
box(black,0,2.202,-6.002,2.016,1.019,.027)
plate(label,(0,2.966,-6.011),1.46,.211)
for k in range(7): box(black,0,1.018+k*.081,-6.018,1.69,.039,.04)
for s in (-1,1):
    for i in range(8):
        z=-5.11+i*1.46
        door=s==1 and i in (3,7)
        if door:
            # Four leaves, each with a separate gasket, tinted glass and grab rail.
            for j,d in enumerate((-.352,.352)):
                slot=22+3*((2 if i==7 else 0)+j)
                for edge in (-.321,.321):
                    box(slot,1.267,1.606,z+d+edge,.062,2.319,.051)
                for y,h in ((.507,.117),(1.433,.088),(2.715,.083)):
                    box(slot,1.267,y,z+d,.061,h,.66)
                box(slot+1,1.269,1.612,z+d,.015,2.14,.608)
                box(slot+2,1.224,1.47,z+d,.037,.037,.62)
        else:
            g.face(g.glass,[(s*1.244,y,z+q) for y,q in [(1.44,-.73),(1.44,.73),(2.817,.73),(2.817,-.73)]],(s,0,0))
            for y in (2.331,2.718):box(black,s*1.25,y,z,.027,.045,1.459)
            for d in (-.33,.33):
                box(dark,s*.846,1.606,z+d,.572,.474,.144,.059)
                box(blue,s*.846,1.832,z+d,.537,.096,.113,.038)
            beam(g.amber,(s*.578,1.384,z-.486),(s*.578,2.93,z-.486),.016)
        box(black,s*1.242,2.108,z-.73,.092,1.493,.068)
        if not door:box(g.amber,s*1.257,.517,z,.03,.047,.112)
    beam(steel,(s*.574,2.727,-5.54),(s*.574,2.727,5.43),.024)
    box(trim,s*1.185,2.112,5.85,.169,1.754,.23,.048)
    box(black,s*1.094,2.038,5.978,.139,1.836,.081)
    beam(black,(s*1.074,2.77,5.921),(s*1.358,2.66,6.214),.032)
    box(black,s*1.36,2.447,6.196,.148,.446,.155,.047)
    box(steel,s*1.36,2.447,6.107,.124,.404,.028)
    box(g.low_beam,s*.839,.865,6.112,.369,.146,.054,.021)
box(black,0,2.946,6.009,2.197,.334,.072)
g.face(label,[(.922,2.84,6.062),(-.922,2.84,6.062),(-.922,3.066,6.062),(.922,3.066,6.062)],(0,0,1),[(0,0),(1,0),(1,1),(0,1)])
box(black,-.55,1.353,5.596,1.02,.294,.712,.131)
for i in range(16):
    def wheel(k):return (-.643+.18*cos(k*pi/8),2.03+.086*sin(k*pi/8),5.431+.157*sin(k*pi/8))
    beam(black,wheel(i),wheel(i+1),.018)
box(dark,-.643,1.775,4.825,.585,.893,.171,.081)
for j in range(16):
    def nose(k,y):
        x=(k-8)*.133
        return (x,y,6.045+.077*(1-x*x))
    g.face(g.glass,[nose(j,1.24),nose(j+1,1.24),nose(j+1,2.8),nose(j,2.8)],(0,0,1),
           [(u/16,v) for u,v in [(j,0),(j+1,0),(j+1,1),(j,1)]])
box(trim,0,.717,.08,2.478,.635,5.71,.04)
for z in [-5.06,5.16]:box(trim,0,.717,z,2.477,.635,1.81,.04)
box(trim,0,3.26,.08,2.21,.27,10.95,.105)
box(steel,0,3.408,-2.47,1.8,.03,2.1)
for s in (-1,1):
    plate(label,(s*1.292,2.503,3.65),1.28,.26,s)
    plate(rear,(s*1.254,3.22,-.95),2.28,.295,s)
    plate(hose,(s*1.284,.937,1.453),2.735,.659,s)
    for y in (.49,.58,.67,.76,.85):
        box(blue,s*1.257,y,-4.935,.026,.044,1.95)
    for j in range(27):
        def arc(k):return (s*1.26,2.947+.345*sin(pi*k/27),.42+4.92*k/27)
        beam(g.amber,arc(j),arc(j+1),.047)
    for j,m in enumerate((g.stop,g.stop,g.indicator(s),g.lamp)):
        box(m,s*1.07,.71+j*.135,-6.049,.166,.107,.115,.029)
box(black,0,.56,-6.025,2.48,.24,.244,.06)
# Curved fascia with recessed bumper, windshield gasket and twin wipers.
box(black,0,.433,6.024,2.44,.25,.327,.10)
box(trim,0,.81,6.035,2.22,.359,.133,.059)
box(white,0,.758,6.108,.49,.169,.014,.008)
for s in (-1,1):
    box(steel,s*.86,.758,6.107,.389,.037,.04,.009)
    box(g.amber,s*1.085,.598,6.11,.111,.043,.031,.01)
    beam(black,(s*.886,1.166,6.095),(s*.52,2.25,6.096),.016)
    beam(black,(s*.966,1.413,6.103),(s*.46,1.916,6.104),.027)
    box(blue,s*1.269,1.415,4.006,.041,.11,.74)
    for k in range(4):box(blue,s*1.27,.58+k*.106,4.21,.018,.046,.34)
    for k in range(7):box(g.amber,s*1.269,.531+k*.087,-5.04,.015,.018,1.65)
    for k in range(3):box(g.amber,s*(.15+.191*k),3.086,6.026,.116,.05,.016)
    for k in range(8):
        if s==1 and k in (3,7):continue
        box(steel,s*1.268,2.379,-5.083+k*1.461,.012,.012,1.264)
    box(trim,s*1.248,2.979,0,.014,.038,11.59)
# Rake the front glass and wrap the leading corners.
for slot,(verts,indices) in g.parts.items():
    if slot==21:continue
    for j,(x,y,z,*rest) in enumerate(verts):
        if z>5.42:
            t=min(1,(z-5.42)/.57)
            z-=t*(.117*max(0,y-1.12)+.117*(abs(x)/1.31)**4)
            x*=1-.042*t*t
            verts[j]=(x,y,z,*rest)
g.save('ny_bus')
