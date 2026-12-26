import re, html
from pathlib import Path
from reportlab.platypus import SimpleDocTemplate, Paragraph, Spacer, PageBreak, Table, TableStyle, Image, KeepTogether
from reportlab.platypus.tableofcontents import TableOfContents
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib import colors
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.lib.pagesizes import A4
from pypdf import PdfReader

ROOT=Path(__file__).resolve().parents[1]
VERSION='0.4.312'
OUT=ROOT/f'output/pdf/MW-Editor-Tools-User-Manual-{VERSION}.pdf'
OUT.parent.mkdir(parents=True,exist_ok=True)
for name,file in [('Body','calibri.ttf'),('BodyBold','calibrib.ttf'),('BodyItalic','calibrii.ttf')]:
    pdfmetrics.registerFont(TTFont(name,'C:/Windows/Fonts/'+file))
pdfmetrics.registerFontFamily('Body',normal='Body',bold='BodyBold',italic='BodyItalic',boldItalic='BodyBold')
navy = colors.HexColor('#122b3c')
teal = colors.HexColor('#087a87')
grey = colors.HexColor('#435967')
accent = colors.HexColor('#5cdeea')
paper = colors.HexColor('#f9fbfc')
frame = colors.HexColor('#263d49')
base=ParagraphStyle('body',fontName='Body',fontSize=11,leading=15,textColor=colors.HexColor('#203644'),spaceAfter=8,splitLongWords=True)
styles={
 'body':base,
 'h1':ParagraphStyle('title',parent=base,fontName='BodyBold',fontSize=43,leading=46,textColor=colors.white,spaceAfter=10),
 'h2':ParagraphStyle('section',parent=base,fontName='BodyBold',fontSize=25,leading=29,textColor=navy,spaceBefore=13,spaceAfter=10,keepWithNext=True),
 'h3':ParagraphStyle('subsection',parent=base,fontName='BodyBold',fontSize=15,leading=19,textColor=teal,spaceBefore=10,spaceAfter=6,keepWithNext=True),
 'table':ParagraphStyle('table',parent=base,fontSize=9.3,leading=11.8,spaceAfter=0),
 'th':ParagraphStyle('th',parent=base,fontName='BodyBold',fontSize=9.3,leading=11.8,textColor=colors.white,spaceAfter=0),
 'list':ParagraphStyle('list',parent=base,leftIndent=15,firstLineIndent=0,bulletIndent=1,spaceAfter=4),
 'code':ParagraphStyle('code',parent=base,fontName='Courier',fontSize=8.2,leading=11,backColor=colors.HexColor('#edf3f6'),borderPadding=8,spaceBefore=5,spaceAfter=12),
 'cover_label':ParagraphStyle('cover_label',parent=base,fontName='BodyBold',fontSize=11,leading=14,textColor=accent,spaceAfter=11),
 'cover_subtitle':ParagraphStyle('cover_subtitle',parent=base,fontSize=19,leading=23,textColor=colors.HexColor('#e5f2f6'),spaceAfter=9),
 'cover_meta':ParagraphStyle('cover_meta',parent=base,fontSize=10,leading=14,textColor=colors.HexColor('#c8dfe6')),
 'caption':ParagraphStyle('caption',parent=base,fontSize=10,leading=13,textColor=grey,spaceBefore=6,spaceAfter=12),
 'toc':ParagraphStyle('toc',parent=base,fontSize=11,leading=17,spaceBefore=3,leftIndent=0,rightIndent=18),
}
def clean(s):
    return s.replace('\u2014','-').replace('\u2013','-').replace('\u2011','-')
def slug(s):return re.sub(r'[^a-z0-9 -]','',s.lower()).replace(' ','-')
def inline(s):
    s=html.escape(clean(s))
    s=re.sub(r'`([^`]+)`',r'<font name="Courier" size="9">\1</font>',s)
    s=re.sub(r'\*\*(.+?)\*\*',r'<b>\1</b>',s)
    s=re.sub(r'\[([^\]]+)\]\(([^)]+)\)',lambda m:'<link href="'+m[2]+'" color="#087b96">'+m[1]+'</link>',s)
    return s
class Manual(SimpleDocTemplate):
    def afterFlowable(self,f):
        if isinstance(f,Paragraph) and hasattr(f,'section_key'):
            self.canv.bookmarkPage(f.section_key)
            self.canv.addOutlineEntry(f.getPlainText(),f.section_key,0,False)
            self.notify('TOCEntry',(0,f.getPlainText(),self.page,f.section_key))
class Screenshot(Image):
    def draw(self):
        # A single opaque raster, clipped by a fraction of a point inside the
        # crop, with a continuous frame to cover edge antialiasing in PDF viewers.
        c = self.canv
        c.saveState()
        c.setFillColor(frame)
        c.rect(-1, -1, self.drawWidth + 2, self.drawHeight + 2, stroke=0, fill=1)
        inset = .45
        clip = c.beginPath()
        clip.rect(inset, inset, self.drawWidth - 2 * inset, self.drawHeight - 2 * inset)
        c.clipPath(clip, stroke=0, fill=0)
        super().draw()
        c.restoreState()

def page_design(c,doc):
    w,h=A4
    c.saveState()
    c.setFillColor(paper)
    c.rect(0,0,w,h,stroke=0,fill=1)
    if doc.page==1:
        c.setFillColor(navy)
        c.rect(0,h-306,w,306,stroke=0,fill=1)
        c.setFillColor(accent)
        c.rect(43,h-249,72,3,stroke=0,fill=1)
    else:
        c.setFillColor(navy)
        c.rect(0,h-33,w,33,stroke=0,fill=1)
        c.setFont('BodyBold',8)
        c.setFillColor(accent)
        c.drawString(43,h-21,'MW EDITOR TOOLS')
        c.setFillColor(colors.white)
        c.drawRightString(w-43,h-21,'CITIES: SKYLINES II ASSET EDITOR')
    c.setStrokeColor(colors.HexColor('#bdccd5'))
    c.line(43,35,w-43,35)
    c.setFont('Body',9)
    c.setFillColor(grey)
    c.drawString(43,21,'User manual  |  '+VERSION)
    c.drawRightString(w-43,21,str(doc.page))
    c.restoreState()

lines=(ROOT/'docs/USER_MANUAL.md').read_text(encoding='utf-8-sig').splitlines()
story = [
    Spacer(1,15),
    Image(str(ROOT/'UI/src/assets/mw-editor-tools.png'),width=48,height=48,hAlign='LEFT'),
    Spacer(1,16),
    Paragraph('CITIES: SKYLINES II  /  ASSET EDITOR',styles['cover_label']),
    Paragraph('MW Editor Tools',styles['h1']),
    Paragraph('User manual',styles['cover_subtitle']),
    Paragraph(f'Version {VERSION}',styles['cover_meta']),
    Spacer(1,79),
    Paragraph('Contents',styles['h2']),
]
toc=TableOfContents();toc.levelStyles=[styles['toc']];story += [toc,PageBreak()]
new_page_sections = {'Replace and viewport targeting','Straight fences with End-to-End','Components','Colors','Tools','Build and check a package','Test without local assets','Workspace saving'}
new_page_subsections = {'Replace with a copied element','Select fields','Localization','Pack priorities','Review the preview','Color picker','Asset overview','Tools options'}
i=0
while i<len(lines) and lines[i]!='## Install or update':i+=1
while i<len(lines):
    s=lines[i].strip()
    if not s:i+=1;continue
    if s.startswith('## '):
        title=s[3:]
        if title in new_page_sections: story.append(PageBreak())
        p=Paragraph('<a name="'+slug(title)+'"/>'+inline(title),styles['h2']);p.section_key=slug(title);story.append(p);i+=1;continue
    if s.startswith('### '):
        title=s[4:]
        if title in new_page_subsections: story.append(PageBreak())
        story.append(Paragraph(inline(title),styles['h3']));i+=1;continue
    picture=re.fullmatch(r'!\[([^\]]*)\]\(([^)]+)\)',s)
    if picture:
        image_path=(ROOT/'docs'/picture[2]).resolve()
        if not image_path.is_relative_to(ROOT/'docs') or not image_path.is_file():
            raise ValueError(f'Missing or invalid manual screenshot: {picture[2]}')
        screenshot=Screenshot(str(image_path),mask=None)
        max_height={"replace-selection":173,"replacement-search":218,"object-info":435,"pack-preview":465,"component-fields":390,"keyboard-shortcuts":240,"tools-options":235,"environment-options":305}.get(image_path.stem,390)
        scale=min((A4[0]-98)/screenshot.imageWidth,max_height/screenshot.imageHeight)
        screenshot.drawWidth=screenshot.imageWidth*scale
        screenshot.drawHeight=screenshot.imageHeight*scale
        screenshot.hAlign='CENTER'
        story.append(KeepTogether([Spacer(1,5),screenshot,Paragraph(inline(picture[1]),styles['caption'])]))
        i+=1;continue
    if s.startswith('```'):
        code=[];i+=1
        while i<len(lines) and not lines[i].strip().startswith('```'):code.append(lines[i]);i+=1
        story.append(Paragraph('<br/>'.join(html.escape(x) for x in code),styles['code']));i+=1;continue
    if s.startswith('|'):
        rows=[]
        while i<len(lines) and lines[i].strip().startswith('|'):
            cells=[c.strip() for c in lines[i].strip().strip('|').split('|')]
            if not all(re.fullmatch(r':?-+:?',c) for c in cells):rows.append(cells)
            i+=1
        count=len(rows[0]);width=A4[0]-86
        first=rows[0][0]
        fractions=[.31,.69] if count==2 else [.25,.375,.375]
        if first=='Symptom':fractions=[.31,.69]
        if first=='Shortcut':fractions=[.25,.75]
        data=[[Paragraph(inline(c),styles['th'] if ri==0 else styles['table']) for c in row] for ri,row in enumerate(rows)]
        t=Table(data,colWidths=[width*f for f in fractions],repeatRows=1,hAlign='LEFT')
        t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,0),navy),('ROWBACKGROUNDS',(0,1),(-1,-1),[colors.HexColor('#eef4f7'),colors.white]),('VALIGN',(0,0),(-1,-1),'TOP'),('LEFTPADDING',(0,0),(-1,-1),9),('RIGHTPADDING',(0,0),(-1,-1),9),('TOPPADDING',(0,0),(-1,-1),5),('BOTTOMPADDING',(0,0),(-1,-1),5),('LINEBELOW',(0,0),(-1,0),.5,navy),('LINEBELOW',(0,1),(-1,-1),.3,colors.HexColor('#d7e3e9'))]))
        if len(rows)<=7:
            if story and isinstance(story[-1],Paragraph):story[-1].keepWithNext=True
            story += [KeepTogether([t]),Spacer(1,10)]
        else:story += [t,Spacer(1,10)]
        continue
    m=re.match(r'^(\d+\.|-)\s+(.*)',s)
    if m:
        story.append(Paragraph(inline(m[2]),styles['list'],bulletText=m[1] if m[1]!='-' else '\u2022'));i+=1;continue
    para=[s];i+=1
    while i<len(lines) and lines[i].strip() and not re.match(r'^(#|!\[|\||```|\d+\. |\s*- )',lines[i]):para.append(lines[i].strip());i+=1
    story.append(Paragraph(inline(' '.join(para)),styles['body']))
doc=Manual(str(OUT),pagesize=A4,leftMargin=43,rightMargin=43,topMargin=50,bottomMargin=48,title='MW Editor Tools - User Manual '+VERSION,author='MW Editor Tools',pageCompression=1)
doc.multiBuild(story,onFirstPage=page_design,onLaterPages=page_design)
reader=PdfReader(OUT)
text='\n'.join(p.extract_text() for p in reader.pages)
assert 'Cities2' not in text
for heading in re.findall(r'^## (.+)$','\n'.join(lines),re.M):assert heading in text,heading
assert len(reader.pages)>1
print(f'Created {OUT}: {len(reader.pages)} pages, {OUT.stat().st_size} bytes')
