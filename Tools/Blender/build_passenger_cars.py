"""Metre-scale civilian body tooling. Run python -B Tools/Blender/build_passenger_cars.py."""
import build_response_chassis as g
from build_response_chassis import (face,box,beam,loft,black,rubber,steel,chrome,white,
    glass,red,amber,lamp,trim,dark,add,unit,dot)
from math import sin,cos,pi,sqrt
from collections import defaultdict
g.OUT=g.OUT.parent/'Traffic'
g.OUT.mkdir(exist_ok=True)
# length, width, roof, wheel radius, rear/front axle, belt height,
# rear glass foot/top, windshield top/foot, roof half-width inset, wheel spokes, nose
cars={
'wald_estate':(4.81,1.86,1.50,.335,-1.39,1.44,.957,-2.25,-1.91,.32,1.17,.189,10,0),
'wald_hatch':(4.14,1.78,1.46,.312,-1.28,1.31,.912,-1.99,-1.61,.17,1.02,.168,5,1),
'wald_sportback':(4.96,1.91,1.423,.347,-1.43,1.51,.947,-2.05,-.99,.20,1.22,.234,7,2),
'wald_tourer':(4.54,1.865,1.706,.348,-1.357,1.394,1.022,-2.18,-1.96,.29,1.33,.15,8,3),
'mesa_pickup':(5.78,2.035,1.936,.412,-1.72,1.91,1.261,-1.015,-.93,.839,1.52,.147,6,4),
'mesa_roadster':(4.37,1.862,1.275,.32,-1.304,1.31,.863,-1.03,-.69,-.007,.739,.21,5,5),
'mesa_muscle':(4.873,1.956,1.381,.366,-1.414,1.439,1.013,-1.876,-.987,.164,.953,.209,5,6),
'mesa_cruiser':(5.146,1.964,1.491,.357,-1.567,1.51,.994,-1.948,-1.18,.388,1.338,.231,9,7),
'island_defender':(4.267,1.948,1.998,.461,-1.32,1.375,1.245,-2.072,-1.947,.59,.872,.101,5,8),
'island_ev':(4.36,1.816,1.529,.329,-1.396,1.389,.961,-2.071,-1.39,.25,1.268,.194,6,9),
'island_wagon':(4.921,1.916,1.618,.377,-1.473,1.48,1.048,-2.371,-1.982,.234,1.114,.187,7,10),
'island_camper':(5.177,2.025,2.256,.384,-1.546,1.58,1.231,-2.503,-2.42,.903,1.916,.138,6,11),
'summit_shuttle':(5.114,1.995,1.84,.36,-1.564,1.531,1.122,-2.475,-2.178,.435,1.589,.157,10,12),
'summit_crossover':(4.631,1.887,1.699,.367,-1.345,1.407,1.056,-2.231,-1.661,.223,1.213,.195,5,13),
'summit_4wd':(5.335,2.037,1.933,.414,-1.572,1.574,1.236,-2.572,-2.375,.539,1.295,.121,8,14),
'summit_sedan':(4.72,1.842,1.476,.342,-1.396,1.456,.959,-1.851,-1.083,.239,1.187,.193,6,15)}
def smooth(m,start):
    vs=g.parts[m][0]
    groups=defaultdict(list)
    for v in vs[start:]:groups[v[:3]].append(v[3:6])
    for k in range(start,len(vs)):
        v=vs[k]
        ns=[n for n in groups[v[:3]] if dot(n,v[3:6])>.54]
        vs[k]=(*v[:3],*unit(tuple(map(sum,zip(*ns)))),*v[6:])
def wheel(s,z):
    def pt(x,d,a):return (s*(w+x),r+d*cos(a),z+d*sin(a))
    def ring(m,profile):
        start=len(g.parts[m][0])
        loft(m,[[pt(x,d*r,k*pi/18) for k in range(36)] for x,d in profile])
        smooth(m,start)
    rim=.587 if rugged else (.755 if id in (2,5,6,9) else .677)
    # Keep the outer profile monotonic so loft winds the sidewall outward.
    ring(rubber,[(-.277,.81),(-.258,.966),(-.219,1),(-.069,1),(-.032,.943),(-.021,.812),(-.018,rim)])
    ring(steel,[(-.042,rim),(-.009,rim),(-.003,rim-.036)])
    ring(black,[(-.009,rim-.042),(-.001,rim-.047)])
    ring(steel,[(0,.41),(.002,.394)])
    ring(dark,[(.004,.229),(.022,.184)])
    ring(chrome,[(.022,.109),(.025,.081)])
    for j in range(spokes):
        a=2*pi*j/spokes
        for shift in ([-.096,.096] if id in (1,5,10,13,15) else [0]):
            t=.048 if spokes>7 or shift else .116
            d=.32 if id==9 else t
            outer=a+shift*1.94
            loft(chrome if id not in (4,8,14) else dark,
                 [[pt(x,.164*r,a+shift-t),pt(x,.164*r,a+shift+t),
                   pt(x-.01,(rim-.033)*r,outer+d),pt(x-.01,(rim-.033)*r,outer-d)] for x in (.015,.026)])
    if rugged:
        for j in range(28):
            a=j*pi/14
            face(dark,[pt(-.031,.927*r,a-.049),pt(-.031,.927*r,a+.049),
                       pt(-.014,.804*r,a+.046),pt(-.014,.804*r,a-.046)],(s,0,0))
def width(z):
    d=max(0,(abs(z)-L+.386)/.386)
    return w-.179*d*d
def belt(z):
    return B-.057*z/L-(.053 if rugged else .136)*max(0,(z-cowl)/(L-cowl))**1.68
def shell():
    g.wheel_rig(w-.1385,r,[rear,front],lambda:wheel(1,0))
    stations={-L,L}
    for s in (-1,1):
        for t in (.025,.081,.154,.245,.391):stations.add(s*(L-t))
    stations.update([rear,front,cowl,back,0])
    for z in (rear,front):
        for s in (-1,1):stations.add(z+s*(r+.049))
        for j in range(19):stations.add(z+(r+.046)*cos(pi*j/18))
    if id==5:stations.update((back+.013,cowl-.013))
    def section(z):
        a=width(z)
        y=belt(z)
        d=min(abs(z-front),abs(z-rear))
        floor=r+sqrt(max(0,(r+.046)**2-d*d)) if d<=r+.046001 else r*.647
        h=y-floor
        well=.33 if id==5 and back<z<cowl else 0
        return [(s*x,k,z) for s in (-1,1) for x,k in
                ([(a-.142,floor),(a-.041,floor+.021),(a-.006,floor+.24*h),
                (a-.024,floor+.417*h),(a-.004,floor+.747*h),(a,floor+.81*h),
                (a-.018,y-.041),(a-.079,y-.006),(a*.74,y+.023-well),(a*.21,y+.041-well)][::(-s)])]
    start=len(g.parts[trim][0])
    loft(trim,[section(z) for z in sorted({round(v,7) for v in stations})])
    smooth(trim,start)
    box(black,0,r*.988,0,w*1.49,.31,2*L-.358,.118)
    for s in (-1,1):
        for axle in (rear,front):
            def p(theta,d,x):return (s*(w+x),r+d*sin(theta),axle+d*cos(theta))
            for j in range(20):
                a,b=j*pi/20,(j+1)*pi/20
                for m,d1,d2,x1,x2 in [(black,r+.036,r+.043,-.20,.013),
                        (dark if rugged else trim,r+.043,r+(.104 if rugged else .074),.013,.018),
                        (trim,r+(.104 if rugged else .074),r+(.122 if rugged else .092),.018,-.046)]:
                    face(m,[p(a,d1,x1),p(b,d1,x1),p(b,d2,x2),p(a,d2,x2)],(s,.14,0))
        mid=(front+rear)/2
        box(dark if rugged else trim,s*(w-.041),r*.82,mid,.106,.115,front-rear-2*r-.106,.028)
        box(steel if rugged else chrome,s*(w+.009),r*.84,mid,.022,.027,front-rear-2*r-.198)
def cabin():
    # Tapered greenhouse with a curved roof cap and independent glazed apertures.
    def station(t):
        z=back+(aft-back)*t
        f=cowl+(fore-cowl)*t
        a=w-.087-(inset-.087)*t
        return z,f,a
    def corner(t,z):
        return (belt(z)+.006)*(1-t)+(H-.047)*t
    if id!=5:
        rings=[]
        for t in (0,.06,.889,1):
            z,f,a=station(t)
            rings.append([(s*(a-e),corner(t,p)+h,p) for s in (-1,1) for p,e,h in
                [(z,.096,0),(z+.07,.009,0),(f-.109,0,0),(f,.113,0)][::(-s)]])
        z,f,a=station(1)
        for h,e in [(.029,.043),(.047,.124)]:
            rings.append([(s*(a-e-q),H-.047+h,p) for s in (-1,1) for p,q in
                  [(z+e,.096),(z+.07+e,.009),(f-.109-e,0),(f-e,.113)][::(-s)]])
        start=len(g.parts[trim][0])
        loft(trim,rings)
        smooth(trim,start)
    for side in (1,-1):
        if side<0 and id==5:continue
        def pane(t,u,offset):
            z,f,a=station(t)
            base=f if side>0 else z
            return (u*(a-.114),corner(t,base),base+side*(offset+.042*(1-u*u)))
        for m,low,hi,edge,off in [(black,.029,.98,1,.012),(glass,.081,.939,.961,.019)]:
            for k in range(8):
                u,v=edge*(k/4-1),edge*((k+1)/4-1)
                face(m,[pane(low,u,off),pane(low,v,off),pane(hi,v,off),pane(hi,u,off)],(0,1,side),
                    [((x+1)/2,t) for x,t in ((u,0),(v,0),(v,1),(u,1))])
        for x in (-.47,.47):
            beam(black,pane(.111,x-.34,.023),pane(.139,x+.345,.026),.011)
        if id==5:
            for sign in (-1,1):beam(trim,pane(0,sign,0),pane(1,sign,.012),.045)
            beam(black,pane(1,-1,.016),pane(1,1,.016),.036)
    for s in (-1,1):
        if id!=5:
            cuts=([0,.261,.612,1] if id in (0,3,10,11,12,14) else
                  [0,.47,1] if id not in (6,8) else [0,.319,1])
            def sidepoint(t,u,delta):
                z,f,a=station(t)
                p=z+.143+u*(f-z-.302)
                return (s*(a+delta),corner(t,p),p)
            for j,(a,b) in enumerate(zip(cuts,cuts[1:])):
                for m,delta,e,lo,hi in [(black,.009,0,.058,.948),(glass,.017,.013,.107,.884)]:
                    face(m,[sidepoint(lo,a+e,delta),sidepoint(lo,b-e,delta),
                         sidepoint(hi,b-e-.012,delta),sidepoint(hi,a+e+(.077 if j==0 else 0),delta)],(s,0,0))
            for t in (.06,.943):
                beam(chrome if not rugged else black,sidepoint(t,0,.015),sidepoint(t,1,.015),.012)
        # Recessed door handles and shadow lines.
        start=max(back+.152,rear+.133)
        ends=[start,(start+cowl)*.5,cowl-.088] if id not in (5,6,8) else [start,cowl-.088]
        for j,p in enumerate(ends):
            low=r+.13 if min(abs(p-rear),abs(p-front))>r+.05 else 2*r+.09
            beam(dark,(s*(w-.004),low,p),(s*(w-.007),belt(p)-.033,p),.007)
            if j<len(ends)-1:
                box(black,s*(w-.003),belt(p)-.095,p+.165,.03,.044,.171,.014)
                box(chrome if id%3==0 else trim,s*(w+.01),belt(p)-.088,p+.162,.026,.027,.151,.011)
        beam(g.detachable(black,g.mirror(s)),(s*(w-.115),B,cowl-.278),(s*(w+.072),B+.062,cowl-.281),.033)
        box(g.detachable(black,g.mirror(s)),s*(w+.073),B+.07,cowl-.261,.197,.099,.142,.054)
        box(g.detachable(trim,g.mirror(s)),s*(w+.073),B+.101,cowl-.252,.196,.061,.147,.052)
        box(g.detachable(steel,g.mirror(s)),s*(w+.073),B+.073,cowl-.335,.144,.069,.012)

def details():
    y=belt(L)-.12
    tail=belt(-L)-.115
    for s in (-1,1):
        z=s*L
        box(g.detachable(dark if rugged else trim,1 if s>0 else 2),0,r+.019,z-s*.052,w*1.83,.185,.226,.108)
        box(g.detachable(black,1 if s>0 else 2),0,r-.067,z-s*.042,w*1.72,.052,.252,.095)
        if s>0:box(g.detachable(white,1),0,r+.071,z+s*.069,.344 if id in (4,5,6,7) else .46,.108,.017)
        box(black,s*(w-.288),tail,-L+.027,.432,.151,.132,.047)
        if id in (6,15,4):
            for j in range(3):box(g.stop,s*(w-.432+j*.123),tail,-L-.047,.089,.129,.018)
        else:
            box(g.stop,s*(w-.293),tail,-L-.041,.384,.114,.045,.019)
            box(lamp,s*(w-.332),tail-.024,-L-.067,.221,.022,.01)
        box(g.stop,s*(w-.122),tail,-L+.134,.137,.113,.242,.052)
        box(g.indicator(s),s*(w-.128),tail,-L-.063,.089,.092,.034,.012)
        box(g.detachable(g.indicator(s),g.mirror(s)),s*(w+.073),B+.083,cowl-.174,.133,.025,.022)
        if id in (0,8,10,11,12,14):
            box(g.stop,s*(w-.193),tail-.092,-L-.048,.102,.29,.061,.028)
        if id not in (9,11):
            beam(chrome,(s*.547,r-.033,-L),(s*.547,r-.033,-L-.098),.056,14)
            beam(black,(s*.547,r-.033,-L-.098),(s*.547,r-.033,-L-.101),.044,14)
        if id in (5,6,8):
            for x in ([.489,.693] if id==6 else [.59]):
                beam(black,(s*x,y,L-.067),(s*x,y,L+.042),.101,18)
                beam(g.low_beam,(s*x,y,L+.038),(s*x,y,L+.046),.078,18)
            box(g.indicator(s),s*.59,y-.132,L+.021,.14,.053,.058,.012)
        else:
            box(black,s*(w-.309),y,L-.022,.397,.153,.127,.051)
            for j in range(2 if rugged else 1):
                box(g.low_beam,s*(w-.308),y+.031-j*.069,L+.042,.335,.042,.02)
            box(g.indicator(s),s*(w-.113),y,L-.049,.065,.084,.181,.024)
        beam(trim,(s*.51,belt(L-.12)+.032,L-.12),(s*.608,belt(cowl)+.031,cowl),.013)
    # Tailgate outline, plate recess, high stop lamp and hatch wiper.
    if id!=8:
        box(dark,0,tail-.126,-L-.006,.527,.149,.022,.008)
        box(steel,0,tail-.047,-L-.021,.543,.016,.044)
        box(white,0,tail-.133,-L-.019,.375 if id in (4,5,6,7) else .442,.101,.013)
        for j in range(6):
            box(black,(j-2.5)*.049,tail-.131,-L-.029,.022,.054,.007)
        for s in (-1,1):
            beam(dark,(s*.527,tail-.304,-L-.003),(s*.496,tail-.067,-L-.003),.006)
            box(red,s*(w-.296),r+.038,-L-.064,.161,.031,.019)
        box(steel,.336,tail-.118,-L-.011,.105,.026,.027)
    if id in (0,1,3,8,9,10,11,12,13,14):
        z=back+.123*(aft-back)-.074
        beam(black,(-.35,tail+.228,z+.011),(.287,tail+.214,z-.015),.014)
        box(black,0,tail+.216,z,.123,.044,.056)
    elif id in (6,15):
        box(trim,0,belt(-L)+.064,-L+.037,1.474,.061,.168,.037)
        box(g.stop,0,belt(-L)+.062,-L-.049,.36,.021,.014)
    # Lower cooling openings and inset corner lamps.
    panel=(y+r+.05)/2
    if y-r>.23:
        box(black,0,panel,L,.893,.089,.052,.021)
        for j in (-1,0,1):
            box(dark,0,panel+j*.028,L+.03,.829,.008,.009)
        for s in (-1,1):
            box(black,s*(w-.294),panel,L-.017,.242,.099,.113,.044)
            box(steel,s*(w-.294),panel+.018,L+.043,.152,.019,.017)
    if id not in (9,5):
        height=.292 if rugged else .15
        box(g.detachable(black,5),0,y-.03,L,.862,height,.078,.034)
        if id in (0,4,7,10,14):
            for j in range(3):box(g.detachable(chrome,5),0,y-.03+height*(j-1)*.29,L+.044,.839,.014,.018)
        else:
            for j in range(-6,7):box(g.detachable(dark,5),j*.063,y-.03,L+.044,.019,height-.021,.018)
    if id in (2,7,9,13):
        box(g.stop,0,tail+.03,-L-.013,1.21,.036,.038)
    if id in (0,1,3,9,10,12,13,14):
        box(trim,0,H-.034,aft-.056,w*1.52,.066,.238,.03)
        box(g.stop,0,H-.047,aft-.18,.437,.022,.014)
        for s in (-1,1):
            beam(dark,(s*(w-.251),H-.017,aft+.138),(s*(w-.251),H+.017,fore-.121),.022)
    if id==4:
        box(black,0,B+.088,(back-L)/2,w*1.714,.049,L+back-.158)
        for s in (-1,1):
            box(trim,s*(w-.123),B+.148,(back-L)/2,.121,.158,L+back-.128,.04)
            box(black,s*(w-.123),B+.23,(back-L)/2,.136,.036,L+back-.117)
        box(trim,0,B+.123,-L+.063,1.823,.184,.121,.03)
        box(black,0,B+.128,-L-.002,.254,.047,.022)
    if id==5:
        box(black,0,B-.189,(back+cowl)/2,1.411,.141,cowl-back,.02)
        box(black,0,B+.076,back+.194,1.48,.109,.421,.048)
        box(black,0,B-.067,-.042,.152,.162,1.245,.044)
        for s in (-1,1):
            box(dark,s*.699,B-.036,-.06,.098,.234,1.422,.036)
            box(trim,s*.748,B+.018,-.06,.087,.063,1.404,.029)
        for j in range(16):
            def pt(k):return (-.376+.153*cos(k*pi/8),B+.073+.125*sin(k*pi/8),.356+.081*sin(k*pi/8))
            beam(black,pt(j),pt(j+1),.022)
        beam(black,(-.376,B+.071,.362),(-.376,B+.071,.543),.042)
        for s in (-1,1):
            box(dark,s*.383,B+.009,-.479,.493,.428,.19,.081)
            box(black,s*.383,B+.259,-.498,.272,.169,.162,.057)
            beam(steel,(s*.382,B+.12,-.645),(s*.382,B+.248,-.645),.059)
        box(dark,0,B+.041,cowl-.121,1.397,.107,.224,.044)
    if id==8:
        for m,d,z in [(rubber,.413,.241),(steel,.242,.261),(dark,.162,.27)]:
            beam(m,(0,1.095,-L),(0,1.095,-L-z),d,28)
    if id==11:
        box(white,0,H+.048,-.762,1.51,.141,2.39,.062)
        box(dark,0,H+.12,-.691,1.16,.036,1.33)
    if id in (2,7,9,13,15):
        box(glass,0,H+.001,(fore+aft)/2,1.041,.017,(fore-aft)*.68,.044)
if __name__ == '__main__':
    for name,params in cars.items():
        length,width_m,H,r,rear,front,B,back,aft,fore,cowl,inset,spokes,id=params
        L,w=length/2,width_m/2
        rugged=id in (3,4,8,10,11,13,14)
        g.parts=defaultdict(lambda:([],[]))
        shell()
        cabin()
        details()
        region,model=name.split('_')
        g.save(region+'_car_'+model)

