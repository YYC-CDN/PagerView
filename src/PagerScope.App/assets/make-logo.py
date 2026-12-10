# Produced by MrBungle
# 2026-12-10

from PIL import Image, ImageDraw, ImageFilter
S=1024
def logo(size, detail=True):
    img=Image.new("RGBA",(S,S),(0,0,0,0)); d=ImageDraw.Draw(img)
    # radio arcs top-right (signal intercept)
    cx,cy=S*0.72,S*0.30
    arcs=[0.10,0.18,0.255] if detail else [0.12,0.23]
    for i,r in enumerate(arcs):
        rr=S*r
        d.arc([cx-rr,cy-rr,cx+rr,cy+rr],start=-80,end=10,fill=(80,255,170,255),width=int(S*(0.035 if detail else 0.06)))
    d.ellipse([cx-S*0.035,cy-S*0.035,cx+S*0.035,cy+S*0.035],fill=(255,190,60,255))
    # pager body (tilted slightly? keep straight for clarity)
    x0,y0,x1,y1=S*0.06,S*0.36,S*0.86,S*0.94
    d.rounded_rectangle([x0,y0,x1,y1],radius=S*0.09,fill=(28,34,38,255),outline=(60,200,140,255),width=int(S*0.03))
    # belt clip hint / top button
    d.rounded_rectangle([S*0.62,S*0.31,S*0.78,S*0.38],radius=S*0.02,fill=(60,200,140,255))
    # LCD
    lx0,ly0,lx1,ly1=S*0.14,S*0.45,S*0.78,S*0.72
    d.rounded_rectangle([lx0,ly0,lx1,ly1],radius=S*0.03,fill=(8,40,26,255),outline=(30,120,85,255),width=int(S*0.012))
    # FSK burst on the LCD
    bits=[1,0,1,1,0,1,0,0,1,1,0,1]
    n=len(bits); mx0=lx0+S*0.04; mx1=lx1-S*0.04; w=(mx1-mx0)/n; cyl=(ly0+ly1)/2; amp=(ly1-ly0)*0.28
    pts=[]
    for i,b in enumerate(bits):
        y=cyl-amp if b else cyl+amp; pts+=[(mx0+i*w,y),(mx0+(i+1)*w,y)]
    glow=Image.new("RGBA",(S,S),(0,0,0,0)); gd=ImageDraw.Draw(glow)
    gd.line(pts,fill=(80,255,170,220),width=int(S*0.05))
    glow=glow.filter(ImageFilter.GaussianBlur(S*0.015))
    img=Image.alpha_composite(img,glow); d=ImageDraw.Draw(img)
    d.line(pts,fill=(190,255,220,255),width=int(S*(0.025 if detail else 0.045)))
    # buttons
    by=S*0.82; br=S*0.04
    for bx in (S*0.24,S*0.46,S*0.68):
        d.ellipse([bx-br,by-br,bx+br,by+br],fill=(60,200,140,255) if bx<S*0.3 else (70,80,86,255))
    return img.resize((size,size),Image.LANCZOS)
logo(512).save("/tmp/logo/logo512.png"); logo(256).save("/tmp/logo/logo256.png")
icons=[logo(s, detail=s>=48) for s in (16,24,32,48,64,128,256)]
icons[-1].save("/tmp/logo/PagerView.ico",sizes=[(s,s) for s in (16,24,32,48,64,128,256)],append_images=icons[:-1])
sheet=Image.new("RGBA",(900,320),(30,30,30,255))
sheet.paste(logo(256),(10,30),logo(256)); x=290
for s in (16,32,48,64,128):
    im=logo(s,detail=s>=48); sheet.paste(im,(x,150-s//2),im); x+=s+30
sheet.save("/tmp/logo/preview.png")
