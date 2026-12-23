import json, re, subprocess, sys, tempfile
from pathlib import Path
from PIL import Image

HACK = Path(sys.argv[1])
OUT = Path(__file__).parent / "wwwroot"
LAST = 1139
ICONS = HACK / "files/poketool/icongra/poke_icon"
FRONTS = HACK / "files/poketool/pokegra/pokegra"

def function(source, signature):
    start = source.index(signature)
    return source[start:source.index("\n}\n", start) + 3]

def icon_table():
    icon = (HACK / "src/pokemon_icon_idx.c").read_text()
    mon = (HACK / "src/pokemon.c").read_text()
    alola = mon.index("static const u16 sAlolaFormSpecies[]")
    code = """#include <stdio.h>
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32; typedef int BOOL;
#define TRUE 1
#define FALSE 0
#define NELEMS(a) (sizeof(a) / sizeof(*(a)))
#include "constants/species.h"
#include "constants/pokemon.h"
#include "kalos_icon_palettes.inc"
#include "alola_form_icon_palettes.inc"
"""
    code += "".join(re.findall(r"#define \w+_FORM_SPRITE_START \d+\n", mon))
    code += mon[alola:mon.index("};", alola) + 3]
    code += "".join(function(mon, s) for s in ("int GetAlolaFormIndex(", "int GetGen5FormIndex(", "u8 SanitizeMonForm(u16 species, u8 form) {"))
    code += re.search(r"static const u8 sGen5FormIconPalettes.*?;", icon, re.S)[0]
    code += re.search(r"static const u8 sPokemonPalNoBySpeciesAndForm.*?};", icon, re.S)[0]
    code += function(icon, "u32 GetMonIconNaixEx(") + function(icon, "const u8 GetMonIconPaletteEx(")
    code += """int slot(u32 s, u32 f) {
    int gen5 = f ? GetGen5FormIndex(s, f) : -1, alola = GetAlolaFormIndex(s, f);
    if (alola >= 0) return ALOLA_FORM_SPRITE_START + alola;
    if (gen5 >= 0) return GEN5_FORM_SPRITE_START + gen5;
    return SPECIES_IS_GALAR(s) ? 938 + s - SPECIES_ZACIAN : SPECIES_IS_ALOLA(s) ? 832 + s - SPECIES_ROWLET : SPECIES_IS_KALOS(s) ? 668 + s - SPECIES_CHESPIN : s;
}
int main() {
    printf("0 0 %%u %%u 0\\n", GetMonIconNaixEx(1, 1, 0), GetMonIconPaletteEx(1, 0, 1));
    for (u32 s = 1; s <= %d; s++) for (u32 f = 0; f < 28; f++)
        if (!f || GetMonIconNaixEx(s, 0, f) != GetMonIconNaixEx(s, 0, 0))
            printf("%%u %%u %%u %%u %%d\\n", s, f, GetMonIconNaixEx(s, 0, f), GetMonIconPaletteEx(s, f, 0), slot(s, f));
}""" % LAST
    with tempfile.TemporaryDirectory() as tmp:
        (Path(tmp) / "t.c").write_text(code)
        subprocess.run(["gcc", "-w", f"-I{HACK}/include", f"-I{HACK}/src", f"{tmp}/t.c", "-o", f"{tmp}/t"], check=True)
        return [tuple(map(int, line.split())) for line in subprocess.check_output([f"{tmp}/t"], text=True).splitlines()]

def icon_pixels(number):
    png = ICONS / f"poke_icon_{number:08d}.png"
    if png.exists():
        return list(Image.open(png).crop((0, 0, 32, 32)).tobytes())
    data = png.with_suffix(".NCGR").read_bytes()[0x30:]
    return [data[(y // 8 * 4 + x // 8) * 32 + y % 8 * 4 + x % 8 // 2] >> 4 * (x & 1) & 15 for y in range(32) for x in range(32)]

def colours(image):
    p = image.getpalette()
    return [tuple(p[i:i + 3]) for i in range(0, 48, 3)]

def paint(size, pixels, palette):
    image = Image.new("RGBA", size)
    image.putdata([(*palette[v % 16], 255) if v % 16 else (0, 0, 0, 0) for v in pixels])
    return image

lines = (ICONS / "poke_icon_00000000.pal").read_text().split("\n")[3:]
shared = [tuple(map(int, line.split())) for line in lines if line.strip()]
table = icon_table()
sheet = Image.new("RGBA", (32 * 40, 32 * (len(table) // 40 + 1)))
keys = {}
fronts = {}
for i, (species, form, number, palette, slot) in enumerate(table):
    sheet.paste(paint((32, 32), icon_pixels(number), shared[palette * 16:palette * 16 + 16]), (i % 40 * 32, i // 40 * 32))
    key = f"{species}-{form}" if form else str(species)
    keys[key] = i
    if species and (not form or slot != species):
        fronts[key] = slot
sheet.save(OUT / "icons.png", optimize=True)

normal, shiny = (Image.new("RGBA", (80 * 40, 80 * (max(fronts.values()) // 40 + 1))) for _ in range(2))
missing = []
for species in sorted(set(fronts.values())):
    for gender in ("male", "female"):
        path = FRONTS / f"{species:04d}" / gender / "front.png"
        if not path.exists() or not path.stat().st_size:
            continue
        front = Image.open(path)
        if any(v % 16 for v in front.crop((0, 0, 80, 80)).tobytes()):
            break
    else:
        missing.append(species)
        continue
    pixels = front.crop((0, 0, 80, 80)).tobytes()
    at = (species % 40 * 80, species // 40 * 80)
    normal.paste(paint((80, 80), pixels, colours(front)), at)
    shiny.paste(paint((80, 80), pixels, colours(Image.open(path.with_name("back.png")))), at)
normal.save(OUT / "front.png", optimize=True)
shiny.save(OUT / "shiny.png", optimize=True)

(OUT / "sprites.json").write_text(json.dumps({"icons": keys, "fronts": fronts}, separators=(",", ":")))
print(len(table), "icons, no front sprite:", missing)
