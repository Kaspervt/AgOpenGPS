"""Tekent de Tabler-pictogrammen voor btnImages/johan op 128 px in de vier themakleuren.

Gebruik:
    1. Haal Tabler Icons (MIT) op, bijvoorbeeld:
       curl -L -o tabler.tgz https://registry.npmjs.org/@tabler/icons/-/icons-3.24.0.tgz
       tar -xzf tabler.tgz        (geeft package/icons/outline/*.svg)
    2. pip install resvg-py pillow   (in een losse venv)
    3. python maak_iconen.py <map met outline-svg's> <pad naar btnImages/johan>

Elke bestaande naam in btnImages/johan wordt opnieuw getekend (bestandsnaam blijft *_64.png),
plus de namen uit nieuwe-iconen.txt (resourcenaam en Tabler-naam per regel; dezelfde lijst
staat in JohanSkin.cs). kopakker en secties zijn eigen tekeningen en blijven staan, net als alle j-namen
(die tekent teken_eigen.py).
"""
import io
import os
import re
import sys

import resvg_py
from PIL import Image

HIER = os.path.dirname(os.path.abspath(__file__))
KLEUREN = {"licht": "#f8fafc", "groen": "#16a34a", "rood": "#dc2626", "donker": "#1f2937"}
EIGEN = {"kopakker", "secties"}
MAAT = 128
DIKTE = 2.0


def namen(doel):
    al = set()
    for f in os.listdir(doel):
        m = re.match(r"(.+)_(licht|groen|rood|donker)_64\.png$", f)
        if m and m.group(1) not in EIGEN and not m.group(1).startswith("j-"):
            al.add(m.group(1))
    with open(os.path.join(HIER, "nieuwe-iconen.txt"), encoding="utf-8") as f:
        for regel in f:
            delen = regel.split()
            if len(delen) == 2:
                al.add(delen[1])
    return sorted(al)


def teken(svgmap, naam, kleur):
    with open(os.path.join(svgmap, naam + ".svg"), encoding="utf-8") as f:
        svg = f.read()
    svg = svg.replace('stroke="currentColor"', f'stroke="{kleur}"').replace('stroke-width="2"', f'stroke-width="{DIKTE}"')
    png = resvg_py.svg_to_bytes(svg_string=svg, width=MAAT, height=MAAT)
    return Image.open(io.BytesIO(bytes(png))).convert("RGBA")


if __name__ == "__main__":
    svgmap, doel = sys.argv[1], sys.argv[2]
    lijst = namen(doel)
    for naam in lijst:
        for v, k in KLEUREN.items():
            teken(svgmap, naam, k).save(os.path.join(doel, f"{naam}_{v}_64.png"))
    print(f"{len(lijst)} pictogrammen in {len(KLEUREN)} kleuren")
