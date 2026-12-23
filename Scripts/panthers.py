import io, os, sys, zipfile
import numpy as np
import pikepdf
from PIL import Image
from pikepdf import Array, Dictionary, Name, Stream

HUE = 200.5 / 60
BLUE = np.float32([0, .522, .792])
MODE = ''


def recolor(rgb):
    rgb = np.asarray(rgb, np.float32)
    hi, lo = rgb.max(-1), rgb.min(-1)
    c = np.where(hi > lo, hi - lo, 1)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    h = np.where(hi == r, ((g - b) / c) % 6, np.where(hi == g, (b - r) / c + 2, (r - g) / c + 4)) * 60
    s = np.where(hi > 0, (hi - lo) / np.maximum(hi, 1e-6), 0)
    red = (np.abs((h + 180) % 360 - 180) < 35).astype(np.float32)
    if MODE == 'ds':
        new = 1 - np.clip(s / .11, 0, 1)[..., None]
        new = hi[..., None] * new + np.minimum(1, BLUE * (lo / .8)[..., None]) * (1 - new)
        return rgb + (new - rgb) * red[..., None]
    w = np.clip((s - .08) / .12, 0, 1) * np.clip((h - 240) / 12, 0, 1) * np.clip((325 - h) / 15, 0, 1)
    if MODE == 'nes':
        w = np.maximum(w, red * np.clip((s - .3) / .3, 0, 1))
    v = hi * .82
    s = np.minimum(1, s * 1.15)
    p, x = v * (1 - s), v * (1 - s * (HUE - 3))
    return rgb + (np.stack([p, x, v], -1) - rgb) * w[..., None]


assert np.abs(recolor([[.545, .157, .969]]) - [[0, .52, .79]]).max() < .06
assert (recolor([[.9, .1, .1], [.0, .3, .8], [.5, .5, .5]]) == np.float32([[.9, .1, .1], [.0, .3, .8], [.5, .5, .5]])).all()


def pixels(image):
    a = np.array(image)
    a[..., :3] = np.round(recolor(a[..., :3] / 255) * 255)
    return a


def operators(pdf, stream):
    out, changed = [], False
    for ins in pikepdf.parse_content_stream(stream):
        if str(ins.operator) in ('rg', 'RG', 'sc', 'SC', 'scn', 'SCN') and len(ins.operands) == 3:
            old = [float(x) for x in ins.operands]
            new = recolor([old])[0]
            if np.abs(new - old).max() > .002:
                ins = pikepdf.ContentStreamInstruction([round(float(x), 5) for x in new], ins.operator)
                changed = True
        out.append(ins)
    return pikepdf.unparse_content_stream(out) if changed else None


def function(f):
    kind = f.get('/FunctionType')
    if kind == 2 and len(f.get('/C0', [])) == 3:
        for k in ('/C0', '/C1'):
            f[k] = Array([round(float(x), 5) for x in recolor([[float(v) for v in f[k]]])[0]])
    elif kind == 3:
        for g in f.Functions:
            if not g.is_indirect:
                function(g)
    elif kind == 0 and len(f.Range) == 6 and int(f.BitsPerSample) in (8, 16):
        t = np.dtype('>u%d' % (int(f.BitsPerSample) // 8))
        top = np.iinfo(t).max
        a = np.frombuffer(f.read_bytes(), t).reshape(-1, 3)
        f.write(np.round(recolor(a / top) * top).astype(t).tobytes())


def pdf_bytes(data):
    pdf = pikepdf.open(io.BytesIO(data))
    for p in pdf.pages:
        p.contents_coalesce()
    pages = {p.Contents.objgen for p in pdf.pages}
    for o in list(pdf.objects):
        if isinstance(o, (Dictionary, Stream)) and '/FunctionType' in o:
            function(o)
        elif isinstance(o, Dictionary) and '/Function' in o and isinstance(o.Function, Dictionary) and not o.Function.is_indirect:
            function(o.Function)
        if not isinstance(o, Stream):
            continue
        if o.get('/Subtype') == Name.Image and not o.get('/ImageMask'):
            image = pikepdf.PdfImage(o).as_pil_image()
            if image.mode not in ('RGB', 'RGBA', 'P'):
                continue
            image = image.convert('RGB')
            a = pixels(image)
            if (a != np.array(image)).any():
                o.write(a.tobytes())
                o.BitsPerComponent = 8
                if isinstance(o.ColorSpace, Array) and o.ColorSpace[0] == Name.Indexed:
                    o.ColorSpace = Name.DeviceRGB
                for k in ('/DecodeParms', '/Decode'):
                    if k in o:
                        del o[k]
        elif o.objgen in pages or o.get('/Subtype') == Name.Form or o.get('/PatternType') == 1:
            new = operators(pdf, o)
            if new:
                o.write(new)
    out = io.BytesIO()
    pdf.save(out)
    return out.getvalue()


def skin(path):
    src = zipfile.ZipFile(path)
    with zipfile.ZipFile(path + '.new', 'w', zipfile.ZIP_DEFLATED) as dst:
        for item in src.infolist():
            data = src.read(item)
            name = item.filename.lower()
            if name.startswith('__macosx') or name.endswith('/'):
                continue
            if name.endswith('.pdf'):
                data = pdf_bytes(data)
            elif name.endswith('.png'):
                out = io.BytesIO()
                image = Image.open(io.BytesIO(data))
                Image.fromarray(pixels(image.convert('RGBA'))).save(out, 'PNG', dpi=image.info.get('dpi', (72, 72)))
                data = out.getvalue()
            dst.writestr(item.filename, data)
    src.close()
    os.replace(path + '.new', path)


for p in sys.argv[1:]:
    MODE = 'ds' if 'MelonDS' in p else 'nes' if '/NES' in p else ''
    skin(p)
    print(p, os.path.getsize(p))
