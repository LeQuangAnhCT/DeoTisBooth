"""Independent, offline photo booth session and print-layout engine."""
from pathlib import Path
from datetime import datetime
from uuid import uuid4
from PIL import Image, ImageOps, ImageDraw, ImageFont
import json, re, os

LAYOUTS = {'Single 4x6': (1800,1200,1), 'Strip 2x6': (600,1800,3), 'Collage 4x6': (1200,1800,4)}

def font(size):
    for name in ('arial.ttf','DejaVuSans.ttf'):
        try: return ImageFont.truetype(name,size)
        except OSError: pass
    return ImageFont.load_default()

def compose(images, layout, title, color='#ffffff', ink='#151515', overlay=None):
    w,h,n=LAYOUTS[layout]
    if len(images)!=n: raise ValueError(f'Layout requires {n} photos')
    canvas=Image.new('RGB',(w,h),color); d=ImageDraw.Draw(canvas)
    m=round(min(w,h)*.055); gap=m//2; footer=round(h*.13)
    cols=2 if n==4 else 1; rows=(n+cols-1)//cols
    cw=(w-2*m-(cols-1)*gap)//cols; ch=(h-m-footer-(rows-1)*gap)//rows
    for i,photo in enumerate(images):
        im=ImageOps.fit(ImageOps.exif_transpose(photo).convert('RGB'),(cw,ch),Image.Resampling.LANCZOS)
        canvas.paste(im,(m+(i%cols)*(cw+gap),m+(i//cols)*(ch+gap)))
    size=round(min(w,h)*.055); f=font(size)
    while size>12 and d.textlength(title,font=f)>w-2*m:
        size-=2; f=font(size)
    d.text((w//2,h-footer//2),title,font=f,fill=ink,anchor='mm')
    if overlay:
        layer=Image.open(overlay).convert('RGBA').resize((w,h),Image.Resampling.LANCZOS)
        canvas=Image.alpha_composite(canvas.convert('RGBA'),layer).convert('RGB')
    return canvas

def demo_frame(index=0):
    w,h=1280,720; im=Image.new('RGB',(w,h),'#252b35'); d=ImageDraw.Draw(im)
    colors=['#886f68','#627b76','#716b95','#9a7659']; c=colors[index%4]
    d.ellipse((420,65,860,505),fill=c); d.rounded_rectangle((300,430,980,800),100,fill='#171d27')
    d.text((w//2,100),'DEMO CAMERA',font=font(42),fill='white',anchor='mm')
    d.text((w//2,620),f'SAMPLE FRAME {index+1}',font=font(30),fill='white',anchor='mm')
    return im

def save_session(root, event, photos, layout, title, color, overlay=None, source='Demo'):
    event_key=re.sub(r'[^\w -]','_',event).strip(' .')[:70] or 'Event'
    # Prefix makes Windows reserved device names harmless.
    event_key='event_'+event_key
    folder=Path(root)/event_key/(datetime.now().strftime('%Y%m%d-%H%M%S')+'-'+uuid4().hex[:8]); folder.mkdir(parents=True,exist_ok=False)
    for i,p in enumerate(photos): p.convert('RGB').save(folder/f'original-{i+1:02}.jpg',quality=96)
    result=compose(photos,layout,title,color,overlay=overlay)
    result.save(folder/'print.jpg',quality=96,dpi=(300,300))
    meta={'event':event,'created':datetime.now().isoformat(),'layout':layout,'title':title,'source':source,'count':len(photos),'print':'print.jpg'}
    tmp=folder/'session.tmp'; tmp.write_text(json.dumps(meta,ensure_ascii=False,indent=2),encoding='utf-8'); os.replace(tmp,folder/'session.json')
    return folder/'print.jpg'
