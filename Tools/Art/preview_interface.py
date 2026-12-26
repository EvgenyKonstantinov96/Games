"""Reconstruct exported C# UI coordinates with Pillow. These are not Unity screenshots."""
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

import argparse
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('layout',type=Path,help='Directory exported by check_interface.py --output')
args=parser.parse_args()
ROOT=Path(__file__).resolve().parents[2]/'Assets/Resources'
SCALE = 2


def pixels(n):
    return round(n*SCALE)


def channels(bands):
    return tuple(round(max(0,min(1,v))*255) for v in bands)


def sliced(src, width, height):
    dest = Image.new('RGBA',(width,height))
    border = 20
    x_dst = [0,min(border, width//2),width-min(border,width//2),width]
    y_dst = [0,min(border, height//2),height-min(border,height//2),height]
    x_src = [0,border,src.width-border,src.width]
    y_src = [0,border,src.height-border,src.height]
    for y in range(3):
        for x in range(3):
            size = (x_dst[x+1]-x_dst[x], y_dst[y+1]-y_dst[y])
            if min(size) < 1:
                continue
            cell = src.crop((x_src[x],y_src[y],x_src[x+1],y_src[y+1])).resize(size,Image.Resampling.BILINEAR)
            dest.paste(cell,(x_dst[x],y_dst[y]))
    return dest


def render(name):
    page = json.loads((args.layout/(name+'.json')).read_text())
    result = Image.new('RGBA',(pixels(page['width']),pixels(page['height'])), '#0a111c')
    for item in page['items']:
        x,y,w,h = (pixels(item[k]) for k in ['x','y','w','h'])
        if min(w,h) <= 0:
            continue
        rgba = channels(item['color'])
        if item['kind']=='text':
            layer = Image.new('RGBA',(w,h))
            font = ImageFont.truetype(str(ROOT/((item.get('font') or 'UI/ZSRMenuFont')+'.ttf')),max(1,pixels(item['size'])))
            draw = ImageDraw.Draw(layer)
            centered=item['align'].endswith('Center')
            right=item['align'].endswith('Right')
            upper=item['align'].startswith('Upper')
            lines=[]
            for paragraph in item['text'].split('\n'):
                line=''
                for word in paragraph.split():
                    test=(line+' '+word).strip()
                    if draw.textlength(test,font=font)>w and line:
                        lines.append(line)
                        line=word
                    else:
                        line=test
                lines.append(line)
            line_height=pixels(item['size']*1.18)
            ink = line_height * len(lines)
            if ink > h + pixels(item['size'] * .44) and item['text']:
                print(f"{name} overflow {item['text']} (uses {ink/SCALE:.1f} in {h/SCALE:.1f})")
            start=line_height*.5 if upper else h/2-(len(lines)-1)*.5*line_height
            for j,line in enumerate(lines):
                draw.text((w/2 if centered else w if right else 0,start+j*line_height),line,
                          fill=rgba,font=font,anchor='mm' if centered else 'rm' if right else 'lm')
        elif item.get('path'):
            src_path=ROOT/(item['path']+'.png')
            if not src_path.exists():
                src_path=src_path.with_suffix('.jpg')
            src = Image.open(src_path).convert('RGBA')
            if item['kind']=='raw':
                u,v,du,dv=item['uv']
                src=src.crop((round(u*src.width),round((1-v-dv)*src.height),round((u+du)*src.width),round((1-v)*src.height)))
                layer = src.resize((w,h),Image.Resampling.LANCZOS)
            else:
                layer = sliced(src,w,h)
            values=np.asarray(layer,dtype=float)
            if not item.get('enabled',True):
                values *= (.70,.74,.79,.80)
            layer=Image.fromarray(np.uint8(values*np.asarray(rgba)/255))
        else:
            layer=Image.new('RGBA',(w,h),rgba)
        result.alpha_composite(layer,(x,y))
    return result.convert('RGB')


pages = [render(k) for k in ('home','heroes','arsenal','items')]
size = (415,898)
combined=Image.new('RGB',(size[0]*2+10,size[1]*2+10),'#111b29')
for i,page in enumerate(pages):
    combined.paste(page.resize(size,Image.Resampling.LANCZOS),((i%2)*(size[0]+10),(i//2)*(size[1]+10)))
combined.save(args.layout/'production-menu-preview.jpg',quality=91,optimize=True)

faces = [render(k) for k in ('dialogue-max','dialogue-eva')]
duo = Image.new('RGB',(970,1039),'#111b29')
for i,img in enumerate(faces):
    duo.paste(img.resize((480,1039),Image.Resampling.LANCZOS),(490*i,0))
duo.save(args.layout/'production-dialogue-preview.jpg',quality=92,optimize=True)

if (args.layout/'hud.json').exists():
    encounter = 'hud-boss' if (args.layout/'hud-boss.json').exists() else 'hud-damage'
    pages=[render(name) for name in ('hud',encounter)]
    sheet=Image.new('RGB',(830,898),'#111b29')
    for i,page in enumerate(pages):sheet.paste(page.resize((415,898),Image.Resampling.LANCZOS),(415*i,0))
    sheet.save(args.layout/'field-kit-hud-layout.jpg',quality=94,optimize=True)
    pages[0].crop((0,pixels(713),pixels(390),pixels(844))).save(args.layout/'field-kit-hud-strip.png',optimize=True)

if (args.layout/'arsenal-locked.json').exists():
    render('arsenal-locked').save(args.layout/'arsenal-locked-layout.jpg',quality=93,optimize=True)

if (args.layout/'arsenal-inspection-0.json').exists():
    sheet=Image.new('RGB',(830,1824),'#111b29')
    ImageDraw.Draw(sheet).text((12,6),'C# LAYOUT OBSERVER / BLENDER ART - NOT UNITY GAME VIEW',
        font=ImageFont.truetype(str(ROOT/'UI/ZSRMenuFont.ttf'),14),fill='#b9ccdc')
    for i in range(4):
        page=render('arsenal-inspection-'+str(i))
        sheet.paste(page.resize((415,898),Image.Resampling.LANCZOS),((i%2)*415,28+(i//2)*898))
    sheet.save(args.layout/'arsenal-studio-layout.jpg',quality=93,optimize=True)

arsenal_states = ('arsenal-locked', 'arsenal-insufficient', 'arsenal-purchase', 'arsenal-equipped')
if all((args.layout/(name+'.json')).is_file() for name in arsenal_states):
    sheet = Image.new('RGB', (796, 1725), '#111b29')
    ImageDraw.Draw(sheet).text((14, 8), 'АРСЕНАЛ · КОМПОНОВКА C# И РЕНДЕРЫ BLENDER',
        font=ImageFont.truetype(str(ROOT/'UI/ZSRMenuFont.ttf'), 15), fill='#b9ccdc')
    for i, name in enumerate(arsenal_states):
        page = render(name).resize((390, 844), Image.Resampling.LANCZOS)
        sheet.paste(page, (5 + (i % 2) * 396, 29 + (i // 2) * 848))
    sheet.save(args.layout/'arsenal-state-review.jpg', quality=93, optimize=True)
