"""Original side and rear response fleet markings, in a two-row atlas per vehicle."""
from pathlib import Path
import uuid
import re
from PIL import Image,ImageDraw,ImageFont

root=Path(__file__).resolve().parents[2]/'Assets/Resources/Police'
navy='#103869'
ink='#122439'
gold='#ffe04c'
lime='#d7ed33'
red='#be1822'
white='#f6f6ed'
profiles={
 'wald':[('POLIZEI','POLIZEI',navy,lime),('RETTUNGSDIENST','NOTRUF 112','#df331c',white),('FEUERWEHR','FEUERWEHR',red,lime)],
 'mesa':[('SHERIFF','SHERIFF','#463422','#ffc75d'),('PARAMEDIC','AMBULANCE',navy,'#ff7729'),('CANYON FIRE','FIRE RESCUE','#771d19',gold)],
 'island':[('LÖGREGLAN','LÖGREGLAN',navy,lime),('SJÚKRABÍLL','SJÚKRABÍLL','#124a3a',lime),('SLÖKKVILIÐ','SLÖKKVILIÐ',red,lime)],
 'summit':[('POLICE','POLICE','#103064','#f33936'),('AMBULANCE','PARAMEDIC','#123c78','#e52535'),('ALPINE FIRE','FIRE RESCUE','#911823',white)]
}

def label(x,y,width,height,words,fill):
    for size in range(height,14,-3):
        font=ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf",size)
        if font.getlength(words)<=width: break
    pen.text((x,y),words,fill,font=font,anchor='mm')

for region,services in profiles.items():
    for i,(word,back,base,accent) in enumerate(services):
        img=Image.new('RGB',(1024,512),base)
        pen=ImageDraw.Draw(img)
        for edge in (0,225):
            pen.rectangle((0,edge,1024,edge+29),fill=accent)
            if region in ('island','wald'):
                for x in range(0,1024,112):
                    pen.rectangle((x,edge,x+53,edge+29),fill=base)
        for x in (42,80,905,943):
            pen.polygon([(x,206),(x+29,206),(x+72,51),(x+43,51)],fill=accent)
        label(512,122,750,157,word,white if region!='mesa' or i!=0 else gold)
        pen.rectangle((0,256,1024,511),fill=base)
        for x in range(-160,1100,108):
            pen.polygon([(x,511),(x+54,511),(x+126,428),(x+72,428)],fill=accent)
        label(512,334,970,138,back,white)
        path=root/f'Fleet_{region}_{i}.png'
        img.save(path)
        meta=Path(str(path)+'.meta')
        if not meta.exists():
            settings=(root/'T_polizei.png.meta').read_text()
            meta.write_text(re.sub('^guid: .*','guid: '+uuid.uuid4().hex,settings,flags=re.M))

