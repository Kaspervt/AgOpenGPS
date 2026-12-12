"""Eigen lijnpictogrammen voor de instellingenvensters (namen beginnen met j-).

De Tabler-pictogrammen zijn algemeen; voor trekker, werktuig, secties en stuurdelen
verloren ze de betekenis van de originele plaatjes. Deze tekeningen houden het idee
van het origineel (trekker van boven of opzij, werktuigbalk, grens) in dezelfde lijnstijl,
met een accentkleur voor het onderdeel waar de instelling over gaat.

Gebruik:  python teken_eigen.py <pad naar btnImages/johan>   (pip install resvg-py pillow)
"""
import io
import math
import os
import sys

import resvg_py
from PIL import Image

INKT = {"licht": "#f8fafc", "donker": "#1f2937", "groen": "#16a34a", "rood": "#dc2626"}
GROEN, ROOD, BLAUW, GEEL = "#22c55e", "#ef4444", "#3b82f6", "#f59e0b"
MAAT = 256  # groter dan de Tabler-set: deze vullen een grote tegel
D = 2.6  # lijndikte in een vak van 48


# ---------- bouwstenen (I = inkt, wordt per kleurvariant ingevuld) ----------

def lijn(x1, y1, x2, y2, k="I", w=D, dash=None):
    s = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{k}" stroke-width="{w}"{s}/>'


def pad(d, k="I", w=D, fill="none", dash=None):
    s = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<path d="{d}" stroke="{k}" stroke-width="{w}" fill="{fill}"{s}/>'


def rect(x, y, w, h, k="I", r=1.5, fill="none", sw=D):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" stroke="{k}" stroke-width="{sw}" fill="{fill}"/>'


def cirkel(cx, cy, r, k="I", fill="none", sw=D):
    return f'<circle cx="{cx}" cy="{cy}" r="{r}" stroke="{k}" stroke-width="{sw}" fill="{fill}"/>'


def pijl(x1, y1, x2, y2, k="I", w=D, kop=4.0, dubbel=False):
    """rechte pijl met open punt (en eventueel aan beide kanten)"""
    a = math.atan2(y2 - y1, x2 - x1)
    out = [lijn(x1, y1, x2, y2, k, w)]
    for (px, py, hoek) in [(x2, y2, a)] + ([(x1, y1, a + math.pi)] if dubbel else []):
        l = (px - kop * math.cos(hoek - 0.6), py - kop * math.sin(hoek - 0.6))
        r = (px - kop * math.cos(hoek + 0.6), py - kop * math.sin(hoek + 0.6))
        out.append(pad(f"M{l[0]:.2f} {l[1]:.2f} L{px} {py} L{r[0]:.2f} {r[1]:.2f}", k, w))
    return "".join(out)


def boogpijl(cx, cy, r, a1, a2, k="I", w=D, kop=3.6):
    """cirkelboog van a1 naar a2 (graden, 0 = rechts, met de klok mee) met punt bij a2"""
    p = lambda a: (cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a)))
    (x1, y1), (x2, y2) = p(a1), p(a2)
    groot = 1 if abs(a2 - a1) > 180 else 0
    zin = 1 if a2 > a1 else 0
    raak = math.radians(a2 + (90 if a2 > a1 else -90))
    l = (x2 - kop * math.cos(raak - 0.6), y2 - kop * math.sin(raak - 0.6))
    rr = (x2 - kop * math.cos(raak + 0.6), y2 - kop * math.sin(raak + 0.6))
    return (pad(f"M{x1:.2f} {y1:.2f} A{r} {r} 0 {groot} {zin} {x2:.2f} {y2:.2f}", k, w)
            + pad(f"M{l[0]:.2f} {l[1]:.2f} L{x2:.2f} {y2:.2f} L{rr[0]:.2f} {rr[1]:.2f}", k, w))


def trekker(cx, cy, s=1.0, k="I"):
    """trekker van boven, rijrichting omhoog; (cx, cy) is het midden van de achteras"""
    w = D * 0.9 / s
    g = [
        rect(-9.5, -5, 4.2, 10, k, 1.2, sw=w), rect(5.3, -5, 4.2, 10, k, 1.2, sw=w),   # achterwielen
        rect(-4.6, -5.5, 9.2, 10.5, k, 2, sw=w),                                         # cabine
        pad("M-3 -5.5 L-2.6 -15.5 H2.6 L3 -5.5", k, w),                                  # motorkap
        lijn(-6.5, -13.5, -6.5, -9.5, k, w * 1.3), lijn(6.5, -13.5, 6.5, -9.5, k, w * 1.3),  # voorwielen
    ]
    return f'<g transform="translate({cx} {cy}) scale({s})">{"".join(g)}</g>'


def trekker_zij(x, grond, s=1.0, k="I"):
    """trekker van opzij, rijrichting naar rechts; x = achterkant, grond = onderkant wielen"""
    w = D / s
    g = [
        cirkel(7, -7, 6.5, k, sw=w), cirkel(22, -4, 3.8, k, sw=w),
        pad("M1.5 -10 L1.5 -22 L12 -22 L13.5 -13 L25.5 -13 L25.5 -8", k, w),
    ]
    return f'<g transform="translate({x} {grond}) scale({s})">{"".join(g)}</g>'


def balk(x, y, b, k, secties=0, h=4.2):
    """werktuigbalk (gevuld in accentkleur) met eventueel sectiestreepjes"""
    out = [rect(x, y, b, h, k, 1, fill=k, sw=1)]
    for i in range(1, secties):
        xx = x + b * i / secties
        out.append(lijn(xx, y - 0.5, xx, y + h + 0.5, "#0f172a", 1.4))
    return "".join(out)


def klokje(cx, cy, r=6.5, k="I"):
    return cirkel(cx, cy, r, k) + pad(f"M{cx} {cy - r * 0.55} L{cx} {cy} L{cx + r * 0.45} {cy + r * 0.3}", k)


def zandloper(cx, cy, k="I"):
    return pad(f"M{cx-4.5} {cy-6.5} H{cx+4.5} M{cx-4.5} {cy+6.5} H{cx+4.5} "
               f"M{cx-3.5} {cy-6.5} C{cx-3.5} {cy-1} {cx+3.5} {cy+1} {cx+3.5} {cy+6.5} "
               f"M{cx+3.5} {cy-6.5} C{cx+3.5} {cy-1} {cx-3.5} {cy+1} {cx-3.5} {cy+6.5}", k)


def stuur(cx, cy, r=8, k="I"):
    return (cirkel(cx, cy, r, k) + cirkel(cx, cy, r * 0.25, k, sw=D * 0.8)
            + lijn(cx - r, cy, cx - r * 0.25, cy, k) + lijn(cx + r * 0.25, cy, cx + r, cy, k)
            + lijn(cx, cy + r * 0.25, cx, cy + r, k))


def meter(cx, cy, r, naald_graden, k_naald, k="I"):
    """snelheidsmeter: boog van 150 tot 390 graden, naald op de gegeven hoek"""
    a1, a2 = math.radians(150), math.radians(30)
    p1 = (cx + r * math.cos(a1), cy + r * math.sin(a1))
    p2 = (cx + r * math.cos(a2), cy + r * math.sin(a2))
    n = math.radians(naald_graden)
    return (pad(f"M{p1[0]:.2f} {p1[1]:.2f} A{r} {r} 0 1 1 {p2[0]:.2f} {p2[1]:.2f}", k)
            + lijn(cx, cy, cx + r * 0.75 * math.cos(n), cy + r * 0.75 * math.sin(n), k_naald, D * 1.1)
            + cirkel(cx, cy, 1.6, k_naald, fill=k_naald, sw=1))


def u_bocht(k="I", dash=None):
    return pad("M12 44 V22 A12 12 0 0 1 36 22 V44", k, D, dash=dash)


def achteraanzicht(cx, cy, hoek, k="I"):
    """trekker van achteren, gekanteld over hoek graden"""
    g = [rect(-15, -2, 7, 14, k, 2), rect(8, -2, 7, 14, k, 2), rect(-7, -14, 14, 15, k, 2), lijn(-8, 6, 8, 6, k)]
    return f'<g transform="translate({cx} {cy}) rotate({hoek})">{"".join(g)}</g>'


def schakelaar(dicht, lamp_aan):
    out = [cirkel(8, 30, 2.4, "I", fill="I", sw=1), cirkel(24, 30, 2.4, "I", fill="I", sw=1),
           lijn(2, 30, 6, 30), lijn(26, 30, 30, 30)]
    out.append(lijn(9.5, 29, 23, 29) if dicht else lijn(9.5, 28.5, 21, 19))
    gloed = GEEL if lamp_aan else "none"
    out += [pad("M36 24 a6 6 0 1 1 6 0 c0 3 -1.5 4 -1.5 6 h-3 c0 -2 -1.5 -3 -1.5 -6 z".replace("a6 6 0 1 1 6 0", "a6 6 0 1 1 6 0"),
                GEEL if lamp_aan else "I", D, fill=gloed if lamp_aan else "none"),
            lijn(37.6, 34, 40.4, 34), lijn(30, 30, 33, 30)]
    if lamp_aan:
        out += [lijn(39, 10, 39, 13, GEEL), lijn(31, 13, 33, 15, GEEL), lijn(47, 13, 45, 15, GEEL)]
    return "".join(out)


# ---------- de pictogrammen ----------

P = {}

# In-/uitschakeltijden (lookahead): trekker met werktuig, accent = sectie aan of uit
P["j-schakel-aan"] = trekker(22, 22, 0.95) + balk(5, 31, 34, GROEN, 4) + pijl(22, 44, 22, 37.5, GROEN) + klokje(39, 9)
P["j-schakel-uit"] = trekker(22, 22, 0.95) + balk(5, 31, 34, ROOD, 4) + pijl(22, 37.5, 22, 44, ROOD) + klokje(39, 9)
P["j-schakel-vertraging"] = trekker(22, 22, 0.95) + balk(5, 31, 34, ROOD, 4, ) + zandloper(39, 10)

# werktuigtype (zijaanzicht)
P["j-werktuig-voor"] = trekker_zij(4, 40, 1.0) + lijn(29.5, 33, 34, 33) + rect(34, 26, 10, 14, GROEN, 1.5, fill=GROEN, sw=1) + lijn(2, 42, 46, 42, "I", 1.6)
P["j-werktuig-achter"] = trekker_zij(18, 40, 1.0) + lijn(19.5, 32, 14, 32) + lijn(19.5, 26, 14, 30) + rect(3, 27, 11, 13, GROEN, 1.5, fill=GROEN, sw=1) + lijn(2, 42, 46, 42, "I", 1.6)
P["j-werktuig-getrokken"] = (trekker_zij(22, 40, 0.92) + lijn(23.5, 34, 15, 34) + rect(2, 22, 15, 10, GROEN, 1.5, fill=GROEN, sw=1)
                              + cirkel(9, 36.5, 3.5) + lijn(2, 42, 46, 42, "I", 1.6))
P["j-werktuig-tbt"] = (trekker_zij(26, 40, 0.82) + lijn(27, 35, 22, 35) + rect(12, 24, 10, 9, BLAUW, 1.5, fill=BLAUW, sw=1) + cirkel(17, 37, 3)
                        + lijn(12, 35, 9, 35) + rect(1, 28, 8, 11, GROEN, 1.5, fill=GROEN, sw=1) + lijn(1, 42, 47, 42, "I", 1.6))

# werktuig verschuiving, tussenruimte en overlap (bovenaanzicht)
P["j-verschuif-links"] = trekker(30, 18, 0.9) + lijn(30, 23, 30, 30, "I", 1.8) + balk(2, 30, 34, GROEN, 4) + pijl(24, 42, 6, 42, GEEL)
P["j-verschuif-rechts"] = trekker(18, 18, 0.9) + lijn(18, 23, 18, 30, "I", 1.8) + balk(12, 30, 34, GROEN, 4) + pijl(24, 42, 42, 42, GEEL)
P["j-tussenruimte"] = (rect(2, 6, 18, 34, BLAUW, 1, fill="#3b82f633", sw=1.6) + trekker(35, 18, 0.8) + balk(26, 27, 18, GROEN, 2)
                       + pijl(19.5, 40, 26.5, 40, ROOD, 2.2, 3, True))
P["j-overlap"] = (rect(2, 6, 22, 34, BLAUW, 1, fill="#3b82f633", sw=1.6) + trekker(31, 18, 0.8) + balk(19, 27, 24, GROEN, 2)
                  + rect(19, 27, 5, 4.2, GEEL, 0.5, fill=GEEL, sw=1) + pijl(17, 40, 26, 40, GEEL, 2.2, 3, True))
P["j-trekpunt-voor"] = trekker(24, 17, 0.9) + lijn(24, 21, 24, 34) + balk(8, 34, 32, GROEN, 4) + pijl(40, 30, 40, 20, GEEL)
P["j-trekpunt-achter"] = trekker(24, 17, 0.9) + lijn(24, 21, 24, 34) + balk(8, 34, 32, GROEN, 4) + pijl(40, 22, 40, 32, GEEL)

# antenne links / midden / rechts
def antenne(x, k=GROEN, y=26):
    return cirkel(x, y, 3.6, k, fill=k, sw=1) + pad(f"M{x-5.5} {y-6} a7.5 7.5 0 0 1 11 0", k, 2.2)
P["j-antenne-links"] = trekker(24, 32, 1.25) + antenne(15) + pijl(22, 8, 10, 8, GEEL)
P["j-antenne-midden"] = trekker(24, 32, 1.25) + antenne(24) + lijn(24, 4, 24, 12, GEEL, 2, "2 2")
P["j-antenne-rechts"] = trekker(24, 32, 1.25) + antenne(33) + pijl(26, 8, 38, 8, GEEL)

# gps-bron: een of twee antennes, koers
P["j-gps-enkel"] = trekker(24, 36, 1.3) + antenne(24, GROEN, 30)
P["j-gps-dubbel"] = trekker(24, 38, 1.3) + antenne(12, GROEN, 32) + antenne(36, GROEN, 32) + lijn(16, 32, 32, 32, GROEN, 1.8, "2 2.5")
P["j-koers"] = trekker(24, 38, 1.1) + pijl(24, 20, 24, 3, GEEL, 2.8, 5) + boogpijl(24, 20, 12, 230, 300, "I", 2)

# secties: aan de grens, onder snelheid, modus
P["j-grens-uit"] = (lijn(32, 4, 32, 44, GEEL, 3.2) + trekker(22, 22, 0.9) + balk(4, 31, 28, GROEN, 4) + balk(32, 31, 13, ROOD, 1))
P["j-grens-aan"] = (lijn(32, 4, 32, 44, GEEL, 3.2) + trekker(22, 22, 0.9) + balk(4, 31, 41, GROEN, 6))
P["j-onder-snelheid"] = meter(24, 24, 15, 165, ROOD) + balk(10, 40, 28, ROOD, 4)
P["j-secties-ongelijk"] = balk(3, 26, 42, GROEN) + "".join(lijn(x, 25, x, 31.5, "#0f172a", 1.8) for x in (9, 21, 27, 39)) + pijl(3, 38, 9, 38, "I", 1.8, 2.5, True) + pijl(9, 38, 21, 38, "I", 1.8, 2.5, True) + trekker(24, 15, 0.7)
P["j-secties-gelijk"] = balk(3, 26, 42, GROEN, 5) + "".join(pijl(3 + 8.4 * i, 38, 3 + 8.4 * (i + 1), 38, "I", 1.8, 2.2, True) for i in range(5)) + trekker(24, 15, 0.7)

# grens rijden
P["j-grens-opnemen"] = trekker(26, 24, 0.95) + balk(10, 32, 32, GROEN, 4) + lijn(10, 30, 10, 4, ROOD, 2.2, "3 2.5") + cirkel(10, 36, 4, ROOD, fill=ROOD, sw=1)
P["j-grens-secties"] = trekker(20, 22, 0.95) + balk(3, 31, 34, GROEN, 4) + rect(36, 3, 10, 12, "I", 2, sw=2) + lijn(39.5, 6.5, 39.5, 11.5, "I", 2.2) + lijn(42.5, 6.5, 42.5, 11.5, "I", 2.2)

# heffen en zakken (zijaanzicht, werktuig achter)
P["j-zakken"] = trekker_zij(20, 42, 0.95) + lijn(21, 34, 15, 37) + rect(4, 33, 11, 8, GROEN, 1.5, fill=GROEN, sw=1) + pijl(9.5, 18, 9.5, 29, GEEL) + klokje(38, 8, 6)
P["j-heffen"] = trekker_zij(20, 42, 0.95) + lijn(21, 34, 15, 28) + rect(4, 22, 11, 8, GROEN, 1.5, fill=GROEN, sw=1) + pijl(9.5, 18, 9.5, 6, GEEL) + klokje(38, 8, 6)

# stuurrichting, hoeksensor, relais omkeren
P["j-omkeer-stuur"] = stuur(24, 26, 9) + boogpijl(24, 26, 16, 250, 170, GEEL) + boogpijl(24, 26, 16, 290, 370, BLAUW)
P["j-omkeer-was"] = rect(19, 14, 10, 22, "I", 3) + lijn(19, 25, 29, 25, "I", 1.6) + boogpijl(24, 25, 17, 250, 170, GEEL) + boogpijl(24, 25, 17, 290, 370, BLAUW)
P["j-omkeer-relais"] = (rect(14, 16, 20, 18, "I", 2) + pad("M18 25 h3 l2 -4 l2 8 l2 -4 h5", "I", 2)
                        + boogpijl(24, 25, 18, 250, 170, GEEL) + boogpijl(24, 25, 18, 290, 370, BLAUW))
P["j-draaisensor"] = stuur(15, 24, 10) + rect(30, 15, 14, 18, "I", 2) + "".join(lijn(33 + 2.7 * i, 19, 33 + 2.7 * i, 23, GROEN, 1.6) for i in range(4)) + lijn(33, 28, 41, 28, "I", 1.8)
P["j-draaisensor-stroom"] = stuur(15, 24, 10) + meter(37, 26, 9, 300, ROOD) + pad("M37 30 l-2 5 h3 l-2 5", GEEL, 1.8)
P["j-draaisensor-druk"] = stuur(15, 24, 10) + meter(37, 26, 9, 300, ROOD) + pad("M37 31 c-2 3 -2.5 4 -2.5 5 a2.5 2.5 0 0 0 5 0 c0 -1 -0.5 -2 -2.5 -5z", BLAUW, 1.6, fill=BLAUW)

# u-bocht
P["j-ubocht-straal"] = u_bocht() + pijl(24, 22, 32.5, 13.5, ROOD) + cirkel(24, 22, 1.6, ROOD, fill=ROOD, sw=1)
P["j-ubocht-lengte"] = u_bocht() + pijl(42, 44, 42, 10, GEEL, D, 3.5, True)
P["j-ubocht-afstand"] = pad("M12 34 V22 A12 12 0 0 1 36 22 V34", "I") + lijn(3, 38, 45, 38, GEEL, 3) + pijl(24, 9, 24, 37, ROOD, 2.2, 3, True)

# stuurgrenzen en -gedrag
P["j-max-stuursnelheid"] = meter(24, 22, 15, 330, GROEN) + stuur(24, 39, 6)
P["j-min-stuursnelheid"] = meter(24, 22, 15, 175, ROOD) + stuur(24, 39, 6)
P["j-achteruit-sturen"] = trekker(20, 22, 1.05) + pijl(38, 8, 38, 40, GEEL, 2.8, 5)
P["j-kopakker-afstand"] = rect(3, 3, 42, 42, "I", 3) + rect(12, 12, 24, 24, GROEN, 2, sw=2.2).replace('stroke-width="2.2"', 'stroke-width="2.2" stroke-dasharray="3 2.5"') + pijl(3.5, 24, 11.5, 24, GEEL, 2.2, 2.8, True)
P["j-vooruitkijken"] = lijn(24, 2, 24, 46, "I", 2, "3 3") + trekker(24, 42, 0.9) + cirkel(24, 12, 4, GROEN, fill=GROEN, sw=1) + pijl(30, 30, 30, 15, GEEL, 2.2)
P["j-snap-afstand"] = lijn(14, 4, 14, 44, "I", 2.2, "3 3") + lijn(34, 4, 34, 44, GROEN, 3) + pijl(16, 24, 32, 24, GEEL, 2.4, 3.5)
P["j-lijndikte"] = lijn(24, 4, 24, 44, GROEN, 7) + pijl(6, 24, 19, 24, "I", 2.2, 3) + pijl(42, 24, 29, 24, "I", 2.2, 3)
P["j-extra-lijnen"] = lijn(24, 4, 24, 44, GROEN, 3) + lijn(10, 4, 10, 44, "I", 2.2, "4 3") + lijn(38, 4, 38, 44, "I", 2.2, "4 3")
P["j-lichtbalk"] = "".join(rect(2 + 6.6 * i, 19, 5, 10, k, 1, fill=k, sw=1) for i, k in enumerate([ROOD, ROOD, ROOD, GROEN, ROOD, ROOD, ROOD])) + pijl(24, 42, 24, 33, "I", 2)
P["j-stuurbalk"] = lijn(6, 24, 42, 24, "I", 2.4) + pijl(24, 24, 6, 24, GEEL, 2.4) + pijl(24, 24, 42, 24, BLAUW, 2.4) + cirkel(24, 24, 4.5, GROEN, fill=GROEN, sw=1)

# rol (gyroscoop), achteraanzicht
P["j-rol-nul"] = achteraanzicht(24, 24, 0) + lijn(3, 39, 45, 39, GROEN, 3)
P["j-rol-omkeren"] = achteraanzicht(24, 26, -12) + boogpijl(24, 26, 20, 200, 160, GEEL) + boogpijl(24, 26, 20, 340, 380, BLAUW)
P["j-rol-offset-weg"] = achteraanzicht(24, 24, -12) + lijn(3, 40, 45, 40, GROEN, 2.4, "4 3") + boogpijl(24, 24, 20, 330, 300, GEEL)
P["j-was-nul"] = rect(19, 8, 10, 26, "I", 3) + lijn(24, 2, 24, 46, GROEN, 2.4, "3 2.5") + lijn(16, 40, 32, 40, GEEL, 3)

# schakelaar actief gesloten / open
P["j-schakelaar-gesloten"] = schakelaar(True, True)
P["j-schakelaar-open"] = schakelaar(False, False)


# resource -> eigen tekening
KOPPEL = {
    "SectionOnLookAhead": "j-schakel-aan", "SectionLookAheadOff": "j-schakel-uit", "SectionLookAheadDelay": "j-schakel-vertraging",
    "ToolChkFront": "j-werktuig-voor", "ToolChkRear": "j-werktuig-achter", "ToolChkTrailing": "j-werktuig-getrokken", "ToolChkTBT": "j-werktuig-tbt",
    "ToolOffsetNegativeLeft": "j-verschuif-links", "ToolOffsetPositiveRight": "j-verschuif-rechts", "ToolGap": "j-tussenruimte", "ToolOverlap": "j-overlap",
    "ToolHitchPivotOffsetPos": "j-trekpunt-voor", "ToolHitchPivotOffsetNeg": "j-trekpunt-achter",
    "AntennaLeftOffset": "j-antenne-links", "AntennaNoOffset": "j-antenne-midden", "AntennaRightOffset": "j-antenne-rechts",
    "Con_SourcesGPSSingle": "j-gps-enkel", "Con_SourcesGPSDual": "j-gps-dubbel", "Con_SourcesHead": "j-koers",
    "SectionOffBoundary": "j-grens-uit", "SectionOnBoundary": "j-grens-aan", "SectionOffBelow": "j-onder-snelheid",
    "ConT_Asymmetric": "j-secties-ongelijk", "ConT_Symmetric": "j-secties-gelijk",
    "BoundaryRecordTool": "j-grens-opnemen", "BoundarySectionControlOnOff": "j-grens-secties",
    "ConMa_LiftLowerTime": "j-zakken", "ConMa_LiftRaiseTime": "j-heffen",
    "ConSt_InvertDirection": "j-omkeer-stuur", "ConSt_InvertWAS": "j-omkeer-was", "ConSt_InvertRelay": "j-omkeer-relais",
    "ConSt_TurnSensor": "j-draaisensor", "ConSt_TurnSensorCurrent": "j-draaisensor-stroom", "ConSt_TurnSensorPressure": "j-draaisensor-druk",
    "ConU_UturnRadius": "j-ubocht-straal", "ConU_UturnLength": "j-ubocht-lengte", "ConU_UturnDistance": "j-ubocht-afstand",
    "ConV_MaxAutoSteer": "j-max-stuursnelheid", "ConV_MinAutoSteer": "j-min-stuursnelheid", "ConV_RevSteer": "j-achteruit-sturen",
    "HeadlandDistance": "j-kopakker-afstand", "ConV_GuidanceLookAhead": "j-vooruitkijken", "ConV_SnapDistance": "j-snap-afstand",
    "ConV_LineWith": "j-lijndikte", "ConD_ExtraGuides": "j-extra-lijnen", "ConD_LightBar": "j-lichtbalk", "ConD_SteerBarBar": "j-stuurbalk",
    "ConDa_RollSetZero": "j-rol-nul", "ConDa_InvertRoll": "j-rol-omkeren", "ConDa_RemoveOffset": "j-rol-offset-weg", "WizWasZeroReset": "j-was-nul",
    "SwitchActiveClosed": "j-schakelaar-gesloten", "SwitchActiveOpen": "j-schakelaar-open",
}


def svg(inhoud, inkt):
    body = inhoud.replace('"I"', f'"{inkt}"')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48" width="{MAAT}" height="{MAAT}" '
            f'fill="none" stroke-linecap="round" stroke-linejoin="round">{body}</svg>')


def teken(inhoud, inkt):
    png = resvg_py.svg_to_bytes(svg_string=svg(inhoud, inkt), width=MAAT, height=MAAT)
    return Image.open(io.BytesIO(bytes(png))).convert("RGBA")


if __name__ == "__main__":
    doel = sys.argv[1]
    for naam, inhoud in P.items():
        for v, k in INKT.items():
            teken(inhoud, k).save(os.path.join(doel, f"{naam}_{v}_64.png"))
    print(f"{len(P)} eigen pictogrammen in {len(INKT)} kleuren")
