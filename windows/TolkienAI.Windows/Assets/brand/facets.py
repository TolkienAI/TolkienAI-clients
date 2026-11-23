"""
TolkienAI's faceted mark for the desktop app: the website's logo (sage ring + ink T + gold four-point spark,
geometry from the site's logo SVG, viewBox 22 22 64 64) with the ring cut into 11 facets like the site's
3D mark (diamond cross-section, 11 segments, turned 0.2 rad). Light comes from the upper left.

Sage is drawn once as a brush; each facet's light or shade is a white or black overlay, so the only colours
are the palette's sage, ink and gold.

  python facets.py brandmark   -> the 24 x 24 DrawingGroup for App.xaml (BrandMark)
  python facets.py splash      -> the facet Paths for the splash Canvas (200 x 200), one Canvas per facet
"""
import math, sys

N, TURN = 11, 0.2
CX = CY = 12.0
R, HW = 9.0, 1.45            # ring centre radius and half width (the site's 3D tube is 0.15 of the radius)
LIGHT = (-0.7071, -0.7071)   # towards the light: upper left (screen y grows down)

def pt(a, r, s): return (round((CX + r * math.cos(a)) * s, 3), round((CY + r * math.sin(a)) * s, 3))
def poly(points): return "M" + " L".join(f"{x:g},{y:g}" for x, y in points) + " Z"

def facets(s):
    out = []
    for i in range(N):
        a0 = TURN - math.pi / 2 + i * 2 * math.pi / N
        a1 = a0 + 2 * math.pi / N
        am = (a0 + a1) / 2
        for half, (r_from, r_to), sign in (("out", (R + HW, R), 1), ("in", (R, R - HW), -1)):
            n = (sign * math.cos(am), sign * math.sin(am))
            lit = n[0] * LIGHT[0] + n[1] * LIGHT[1]            # -1 .. 1
            quad = [pt(a0, r_from, s), pt(a1, r_from, s), pt(a1, r_to, s), pt(a0, r_to, s)]
            if lit >= 0: overlay = f"#{int(round(lit * 0.42 * 255)):02X}FFFFFF"
            else: overlay = f"#{int(round(-lit * 0.55 * 255)):02X}000000"
            out.append((i, half, poly(quad), overlay))
    return out

def sc(v, s): return round(v * s, 3)
# The T and the spark, from the site's logo SVG (viewBox 22 22 64 64 -> 24 x 24: (v - 22) * 0.375)
def m(v): return (v - 22) * 0.375
T_BAR = [(m(41), m(41.5)), (m(67), m(41.5)), (m(67), m(46.7)), (m(41), m(46.7))]
T_STEM = [(m(51.4), m(46.5)), (m(56.6), m(46.5)), (m(56.6), m(68)), (m(51.4), m(68))]
SPARK = [(m(x), m(y)) for x, y in [(72, 29.5), (73.9, 34.1), (78.5, 36), (73.9, 37.9), (72, 42.5), (70.1, 37.9), (65.5, 36), (70.1, 34.1)]]
SPARK_C = (m(72), m(36))

def scaled(points, s): return [(sc(x, s), sc(y, s)) for x, y in points]

def spark_tris(s):
    """The spark's eight faces from its centre: the two facing the light (upper left) lit, the two facing away shaded."""
    c = (sc(SPARK_C[0], s), sc(SPARK_C[1], s))
    p = scaled(SPARK, s)
    lit, shade = {6, 7}, {2, 3}
    tris = []
    for k in range(8):
        a, b = p[k], p[(k + 1) % 8]
        overlay = "#4DFFFFFF" if k in lit else "#3D000000" if k in shade else None
        if overlay: tris.append((poly([c, a, b]), overlay))
    return tris

def brandmark():
    s = 1.0
    lines = ['<DrawingGroup>', '    <GeometryDrawing Geometry="M0,0 H24 V24 H0 Z" Brush="Transparent" />']
    ring = (f"M{sc(CX + R + HW, s)},{sc(CY, s)} A{R + HW},{R + HW} 0 1 1 {sc(CX - R - HW, s)},{sc(CY, s)} "
            f"A{R + HW},{R + HW} 0 1 1 {sc(CX + R + HW, s)},{sc(CY, s)} Z "
            f"M{sc(CX + R - HW, s)},{sc(CY, s)} A{R - HW},{R - HW} 0 1 0 {sc(CX - R + HW, s)},{sc(CY, s)} "
            f"A{R - HW},{R - HW} 0 1 0 {sc(CX + R - HW, s)},{sc(CY, s)} Z")
    # the ring's own outline is the 11-sided cut, not a circle: draw the facets in sage, then light and shade
    for i, half, d, overlay in facets(s):
        lines.append(f'    <GeometryDrawing Brush="{{StaticResource Sage}}" Geometry="{d}" />')
    for i, half, d, overlay in facets(s):
        lines.append(f'    <GeometryDrawing Brush="{overlay}" Geometry="{d}" />')
    lines.append(f'    <GeometryDrawing Brush="{{StaticResource Text}}" Geometry="{poly(scaled(T_BAR, s))} {poly(scaled(T_STEM, s))}" />')
    lines.append(f'    <GeometryDrawing Brush="#2E000000" Geometry="{poly([(sc(m(41), s), sc(m(45.6), s)), (sc(m(67), s), sc(m(45.6), s)), (sc(m(67), s), sc(m(46.7), s)), (sc(m(41), s), sc(m(46.7), s))])} {poly([(sc(m(54.6), s), sc(m(46.7), s)), (sc(m(56.6), s), sc(m(46.7), s)), (sc(m(56.6), s), sc(m(68), s)), (sc(m(54.6), s), sc(m(68), s))])}" />')
    lines.append(f'    <GeometryDrawing Brush="{{StaticResource Gold}}" Geometry="{poly(scaled(SPARK, s))}" />')
    for d, overlay in spark_tris(s):
        lines.append(f'    <GeometryDrawing Brush="{overlay}" Geometry="{d}" />')
    lines.append('</DrawingGroup>')
    return "\n".join(lines)

def splash():
    s = 200 / 24
    out = []
    for i in range(N):
        parts = [f for f in facets(s) if f[0] == i]
        body = "".join(f'<Path Fill="{{StaticResource Sage}}" Data="{d}" /><Path Fill="{o}" Data="{d}" />' for _, _, d, o in parts)
        out.append(f'<Canvas Tag="facet">{body}</Canvas>')
    out.append(f'<Path x:Name="SplashTBar" Fill="{{StaticResource Text}}" Data="{poly(scaled(T_BAR, s))}" />')
    out.append(f'<Path x:Name="SplashTStem" Fill="{{StaticResource Text}}" Data="{poly(scaled(T_STEM, s))}" />')
    tri = "".join(f'<Path Fill="{o}" Data="{d}" />' for d, o in spark_tris(s))
    out.append(f'<Canvas x:Name="SplashSpark"><Path Fill="{{StaticResource Gold}}" Data="{poly(scaled(SPARK, s))}" />{tri}</Canvas>')
    print(f"<!-- spark centre {sc(SPARK_C[0], s)},{sc(SPARK_C[1], s)} -->", file=sys.stderr)
    return "\n".join(out)

if __name__ == "__main__":
    print(brandmark() if sys.argv[1:] == ["brandmark"] else splash())
