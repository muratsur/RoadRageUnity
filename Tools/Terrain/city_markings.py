"""Make fictional service markings for the six city corridors. Requires Pillow."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import uuid
dest=Path('Assets/Resources/Police')
for code,label,navy,gold in [
 ('detroit','DETROIT','#172d52','#b9d8ee'),('camden','CAMDEN','#162338','#f4bf56'),
 ('stlouis','ST. LOUIS','#144884','#eec890'),('baltimore','BALTIMORE','#191f37','#f6c432'),
 ('chicago','CHICAGO','#196193','#e2f5ff'),('philly','PHILADELPHIA','#11415b','#65d2ff')]:
 for i,job in enumerate(['POLICE','EMS','FIRE']):
    im=Image.new('RGB',(1024,320),[navy,'#f0f2ea','#9e201c'][i])
    d=ImageDraw.Draw(im)
    ink=['white',navy,'#fff3ce'][i]
    trim=[gold,'#c32625','#ffcd58'][i]
    for top in [0,160]:
        for y in [top+10,top+150]:
            d.line((0,y,1024,y),trim,8)
        for x in [24,52,80,893,921,949]:
            d.polygon([(x,121+top),(x+35,39+top),(x+50,39+top),(x+15,121+top)],fill=trim)
        msg=(label+'  '+job) if not top else ['POLICE','AMBULANCE','FIRE RESCUE'][i]
        for size in range(112,36,-2):
            font=ImageFont.truetype('arialbd.ttf',size)
            if font.getlength(msg)<738:break
        d.text((512,77+top),msg,font=font,fill=ink,anchor='mm')
    path=dest/f'Fleet_{code}_{i}.png'
    im.save(path)
    meta=Path(str(path)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nTextureImporter:\n  textureType: 0\n')